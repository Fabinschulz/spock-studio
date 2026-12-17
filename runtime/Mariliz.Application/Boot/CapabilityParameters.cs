using Mariliz.Application.Audit;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Management;
using Mariliz.Application.Timeline;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Boot;

/// <param name="Name">O nome do parâmetro no método do motor ("weeks", "limit").</param>
/// <param name="Nouns">Substantivos que, depois de um número, dizem que ele é este parâmetro (só para contagem).</param>
public sealed record CapabilityParameter(string Name, string Label, ParameterUnit Unit, int Min, int Max, IReadOnlyList<string> Nouns);

/// <param name="Requested">O que a pessoa escreveu; difere de <paramref name="Value"/> quando passou da faixa que o motor aceita.</param>
public sealed record ExtractedParameter(CapabilityParameter Parameter, int Value, int Requested)
{
    public bool Clamped => Value != Requested;

    public string Note => Clamped
        ? $"{Parameter.Label}: pedido {Requested}, o motor aceita de {Parameter.Min} a {Parameter.Max}; usei {Value}."
        : $"{Parameter.Label}: {Value}.";
}

/// <param name="Phrases">Sequências de tokens, já sem acento, que escolhem este valor.</param>
public sealed record FilterChoice(string Value, string Label, IReadOnlyList<string> Phrases);

public sealed record CapabilityFilter(string Name, string Label, IReadOnlyList<FilterChoice> Choices);

/// <summary>O único texto livre que uma capacidade aceita: o assunto de uma busca. Obrigatório, cortado em <paramref name="MaxLength"/>.</summary>
public sealed record CapabilityText(string Name, string Label, int MaxLength);

public sealed record ExtractedFilter(CapabilityFilter Filter, IReadOnlyList<string> Values, IReadOnlyList<string> Labels)
{
    public string Note => $"{Filter.Label}: {string.Join(", ", Labels)}.";
}

/// <summary>
/// Os parâmetros que o Boot sabe tirar do texto, por capacidade, com a faixa que o motor aceita. É a lista que vale: o que o
/// registro do Boot guarda é conferido contra ela de novo ao executar, então um argumento que não está aqui nunca chega ao motor.
/// </summary>
public static class CapabilityParameters
{
    private static readonly string[] Events = ["evento", "eventos", "registro", "registros", "entrada", "entradas"];

    private static CapabilityParameter Weeks(string label = "Período em semanas") =>
        new("weeks", label, ParameterUnit.Weeks, ManagementService.MinWeeks, ManagementService.MaxWeeks, []);

    public static readonly IReadOnlyDictionary<string, IReadOnlyList<CapabilityParameter>> ByCapability =
        new Dictionary<string, IReadOnlyList<CapabilityParameter>>(StringComparer.Ordinal)
        {
            ["management.tracking"] = [Weeks()],
            ["management.report"] = [Weeks()],
            ["platform.timeline"] = [new("limit", "Quantidade de eventos", ParameterUnit.Count, 1, 200, Events)],
            ["platform.audit"] = [new("limit", "Quantidade de registros", ParameterUnit.Count, 1, 200, Events)],
            ["platform.runs"] = [new("limit", "Quantidade de execuções", ParameterUnit.Count, 1, 100, ["execucao", "execucoes"])]
        };

    public static IReadOnlyList<CapabilityParameter> For(string capabilityId) =>
        ByCapability.TryGetValue(capabilityId, out var specs) ? specs : [];

    public static IReadOnlyList<ExtractedParameter> Extract(string capabilityId, string? text)
    {
        var tokens = IntentRecognizer.Tokens(text);
        var found = new List<ExtractedParameter>();
        foreach (var spec in For(capabilityId))
            if (Read(spec, tokens) is { } requested) found.Add(new ExtractedParameter(spec, Math.Clamp(requested, spec.Min, spec.Max), requested));
        return found;
    }

    // Um valor de um parâmetro que veio de um registro gravado: só o que a ficha declara, e sempre dentro da faixa.
    public static int? Bound(string capabilityId, string name, int value) =>
        For(capabilityId).FirstOrDefault(spec => spec.Name == name) is { } spec ? Math.Clamp(value, spec.Min, spec.Max) : null;

    // Texto livre só onde a leitura é uma busca: o valor é dado, vai para o índice como consulta e nunca vira método, caminho ou filtro.
    public static readonly IReadOnlyDictionary<string, CapabilityText> TextByCapability =
        new Dictionary<string, CapabilityText>(StringComparer.Ordinal)
        {
            ["engineering.knowledge_search"] = new("query", "O que procurar no projeto: termos do assunto, nome de função, classe, arquivo ou regra",
                ProjectContentSearchService.MaxQueryLength)
        };

    public static CapabilityText? TextOf(string capabilityId) => TextByCapability.GetValueOrDefault(capabilityId);

    // O texto que chega ao motor: sem linha com cara de segredo, numa linha só e dentro do tamanho da ficha. Nulo quando não sobra nada.
    public static string? BoundText(string capabilityId, string? value)
    {
        if (TextOf(capabilityId) is not { } spec || string.IsNullOrWhiteSpace(value)) return null;
        var clean = string.Join(' ', SecretScanner.RedactLines(value).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (clean.Length > spec.MaxLength) clean = clean[..spec.MaxLength].TrimEnd();
        return clean.Length == 0 || clean == SecretScanner.RedactedLine ? null : clean;
    }

    // Filtros de lista fechada. O que não está na ficha, ou não é um valor do motor, não passa.
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<CapabilityFilter>> FiltersByCapability =
        new Dictionary<string, IReadOnlyList<CapabilityFilter>>(StringComparer.Ordinal)
        {
            ["platform.runs"] = [States()],
            ["platform.timeline"] = [Kinds()],
            ["platform.audit"] = [Categories()],
            ["management.open_items"] = [Assignee()]
        };

    public static IReadOnlyList<ExtractedFilter> ExtractFilters(string capabilityId, string? text)
    {
        var tokens = IntentRecognizer.Tokens(text);
        var found = new List<ExtractedFilter>();
        if (!FiltersByCapability.TryGetValue(capabilityId, out var specs)) return found;
        foreach (var spec in specs)
        {
            var choices = spec.Choices.Where(choice => choice.Phrases.Any(phrase => Contains(tokens, phrase))).ToList();
            if (choices.Count > 0) found.Add(new ExtractedFilter(spec, choices.Select(choice => choice.Value).ToList(), choices.Select(choice => choice.Label).ToList()));
        }
        return found;
    }

    public static IReadOnlyList<string> BoundFilter(string capabilityId, string name, IReadOnlyList<string> values)
    {
        if (!FiltersByCapability.TryGetValue(capabilityId, out var specs)) return [];
        var spec = specs.FirstOrDefault(item => item.Name == name);
        if (spec is null) return [];
        var allowed = spec.Choices.Select(choice => choice.Value).ToHashSet(StringComparer.Ordinal);
        return [.. spec.Choices.Select(choice => choice.Value).Where(value => allowed.Contains(value) && values.Contains(value, StringComparer.Ordinal))];
    }

    // O mesmo casamento do reconhecimento: as palavras em ordem, com até duas outras no meio.
    private static bool Contains(IReadOnlyList<string> tokens, string phrase) => IntentRecognizer.Matches(phrase, tokens);

    private static CapabilityFilter States() => new("states", "Estado",
    [
        new(RunStates.AwaitingApproval, "aguardando aprovação", ["aguardando aprovacao", "pendente de aprovacao"]),
        new(RunStates.Running, "em andamento", ["em andamento"]),
        new(RunStates.Validating, "em validação", ["em validacao"]),
        new(RunStates.Completed, "concluída", ["concluida", "concluidas", "concluido", "concluidos"]),
        new(RunStates.CompletedWithLimitations, "concluída com limitações", ["com limitacoes"]),
        new(RunStates.Failed, "com falha", ["que falhou", "que falharam", "com falha"]),
        new(RunStates.RequiresIntervention, "pede intervenção", ["pede intervencao"]),
        new(RunStates.Cancelled, "cancelada", ["cancelada", "canceladas", "cancelado", "cancelados"])
    ]);

    // "meu" e "minha" soltos ficam de fora: "as tarefas do meu time" não é pedir as suas.
    private static CapabilityFilter Assignee() => new("assignee", "Responsável",
    [
        new(ProjectOpenItems.MineValue, "só as suas", ["minhas", "meus", "atribuidas a mim", "atribuidos a mim", "comigo", "para mim", "pra mim"])
    ]);

    private static CapabilityFilter Kinds() => new("kinds", "Tipo",
    [
        new(TimelineKinds.Harness, "Harness", ["do harness"]),
        new(TimelineKinds.Profile, "perfil", ["do perfil"]),
        new(TimelineKinds.Run, "execuções", ["de execucao", "de execucoes", "das execucoes"]),
        new(TimelineKinds.Decision, "decisões", ["de decisao", "de decisoes"]),
        new(TimelineKinds.Risk, "riscos", ["de risco", "de riscos"]),
        new(TimelineKinds.Sync, "sincronizações", ["de sincronizacao", "de sincronizacoes", "as sincronizacoes"])
    ]);

    private static CapabilityFilter Categories() => new("categories", "Categoria",
    [
        new(AuditCategories.Access, "acesso", ["de acesso"]),
        new(AuditCategories.Context, "contexto de IA", ["de contexto"]),
        new(AuditCategories.Credential, "credenciais", ["credenciais", "de credencial", "de credenciais", "das credenciais", "de conexao", "de conexoes", "das conexoes"]),
        new(AuditCategories.Read, "leituras", ["de leitura", "de leituras"]),
        new(AuditCategories.Decision, "decisões", ["de decisao", "de decisoes"]),
        new(AuditCategories.Change, "mudanças", ["de mudanca", "de mudancas"]),
        new(AuditCategories.Model, "uso de modelo", ["de modelo", "de modelos"])
    ]);

    private static int? Read(CapabilityParameter spec, IReadOnlyList<string> tokens) =>
        spec.Unit == ParameterUnit.Weeks ? ReadWeeks(tokens) : ReadCount(spec, tokens);

    private static int? ReadWeeks(IReadOnlyList<string> tokens)
    {
        for (var i = 0; i < tokens.Count; i++)
        {
            if (!int.TryParse(tokens[i], out var number) || number <= 0 || i + 1 >= tokens.Count) continue;
            var unit = tokens[i + 1];
            if (unit.StartsWith("semana", StringComparison.Ordinal)) return number;
            if (unit.StartsWith("dia", StringComparison.Ordinal)) return (number + 6) / 7;
            if (unit is "mes" or "meses") return number * 4;
            if (unit is "trimestre" or "trimestres") return number * 13;
            if (unit is "semestre" or "semestres") return number * 26;
        }
        // Sem número: as unidades que dizem um período fechado.
        if (tokens.Contains("trimestre")) return 13;
        if (tokens.Contains("semestre")) return 26;
        if (tokens.Contains("mes")) return 4;
        return null;
    }

    private static int? ReadCount(CapabilityParameter spec, IReadOnlyList<string> tokens)
    {
        for (var i = 0; i + 1 < tokens.Count; i++)
            if (int.TryParse(tokens[i], out var number) && number > 0 && spec.Nouns.Contains(tokens[i + 1], StringComparer.Ordinal)) return number;
        return null;
    }
}
