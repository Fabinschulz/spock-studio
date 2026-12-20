using System.Globalization;
using System.Text;
using System.Text.Json;
using Mariliz.Application.Integrations;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Readiness;

/// <summary>
/// Onde a rodada mora na spec da tarefa: <c>&lt;pasta de estado do Harness&gt;/tasks/&lt;CHAVE&gt;/prontidao/</c>. A pasta de estado é a do projeto (<c>.spock</c> ou o nome
/// legado), nunca um nome fixo, e nunca <c>.specs/</c>, que é do ciclo de especificação do projeto. A pasta da tarefa guarda, por enquanto, só a prontidão; documentação,
/// estados e releases da mesma tarefa ganham pastas irmãs depois. O nome do arquivo leva o número da rodada e o começo do hash: duas pessoas que respondem ao mesmo tempo em cópias diferentes
/// geram dois arquivos de nomes diferentes, e o Git junta sem conflito.
/// </summary>
public static class ReadinessSpecPaths
{
    public static string Folder(HarnessNaming naming, string taskKey) => $"{naming.StateDirectory}/tasks/{taskKey.ToUpperInvariant()}/prontidao";

    public static string FileOf(HarnessNaming naming, ReadinessRound round) => $"{Folder(naming, round.TaskKey)}/r{round.Round:D4}-{round.Hash[..8]}.md";
}

/// <summary>
/// A rodada como texto: um markdown curto que a pessoa lê no PR e, no fim, o registro completo (o que a rodada guarda) num bloco que o Spock relê e confere pelo hash.
/// Quem edita o texto de cima não muda o que o Spock lê; quem edita o bloco de baixo invalida a rodada.
/// </summary>
public static class ReadinessSpecFile
{
    private const string RecordHeading = "## Registro da rodada";
    private const string FenceOpen = "```json";
    private const string FenceClose = "```";

    public static string Render(ReadinessRound round)
    {
        var text = new StringBuilder();
        text.Append($"# Tarefa {round.TaskKey}: prontidão para implementar, rodada {round.Round}\n\n");
        text.Append($"Estado: **{StateLabel(round)}**. Avaliada em {Moment(round.At)}. Motivo da rodada: {TriggerLabel(round.Trigger)}.\n\n");

        Section(text, "Perguntas obrigatórias", round.Questions.Where(question => question.Blocking).ToList());
        Section(text, "Perguntas opcionais", round.Questions.Where(question => !question.Blocking && question.Status != ReadinessQuestionStatuses.Dismissed).ToList());
        var dismissed = round.Questions.Where(question => question.Status == ReadinessQuestionStatuses.Dismissed).ToList();
        if (dismissed.Count > 0)
        {
            text.Append("## Perguntas opcionais dispensadas\n\n");
            foreach (var question in dismissed)
            {
                text.Append($"- {question.Text}\n");
                foreach (var answer in question.Answers.Where(answer => answer.Kind == ReadinessAnswerKinds.Dismiss))
                    text.Append($"  - Motivo: {Flat(answer.Text)} ({Who(answer)}, {Moment(answer.At)})\n");
            }
            text.Append('\n');
        }

        text.Append($"{RecordHeading}\n\nEste bloco é lido pelo Spock e conferido pelo hash. Não edite.\n\n{FenceOpen}\n");
        text.Append(JsonSerializer.Serialize(round, IntegrationJson.Options).Replace("\r", "").Replace("\n", " "));
        text.Append($"\n{FenceClose}\n");
        return text.ToString();
    }

    /// <summary>A rodada do bloco de registro, se o arquivo é legível e o hash confere. Nulo para qualquer outra coisa.</summary>
    public static ReadinessRound? TryParse(string content)
    {
        var heading = content.LastIndexOf(RecordHeading, StringComparison.Ordinal);
        if (heading < 0) return null;
        var lines = content[heading..].Replace("\r\n", "\n").Split('\n');
        var open = Array.FindIndex(lines, line => line.Trim() == FenceOpen);
        if (open < 0 || open + 1 >= lines.Length) return null;
        try
        {
            var round = JsonSerializer.Deserialize<ReadinessRound>(lines[open + 1], IntegrationJson.Options);
            return round is { Questions: not null, Impact: not null, Model: not null, Hash.Length: >= 8 } && ReadinessHash.Of(round) == round.Hash ? round : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static void Section(StringBuilder text, string title, IReadOnlyList<ReadinessQuestion> questions)
    {
        if (questions.Count == 0) return;
        text.Append($"## {title}\n\n");
        var number = 1;
        foreach (var question in questions)
        {
            text.Append($"### {number++}. {question.Text}\n\n");
            text.Append($"- Por que importa: {question.Why}\n");
            text.Append($"- Quem costuma responder: {string.Join(", ", question.Owners.Select(OwnerLabel))}\n");
            text.Append($"- Situação: {StatusLabel(question.Status)}\n");
            var answers = question.Answers.Where(answer => answer.Kind == ReadinessAnswerKinds.Answer).ToList();
            if (answers.Count > 0)
            {
                text.Append("- Respostas:\n");
                foreach (var answer in answers)
                {
                    var reference = string.IsNullOrWhiteSpace(answer.Reference) ? "" : $", referência: {Flat(answer.Reference)}";
                    var counted = answer.Valid ? "" : " [não contou: resposta vazia ou evasiva]";
                    text.Append($"  - {Moment(answer.At)}, {Who(answer)}, fonte: {OwnerLabel(answer.Source)}{reference}{counted}: {Flat(answer.Text)}\n");
                }
            }
            text.Append('\n');
        }
    }

    // Uma linha só: a resposta pode ter várias, e o markdown de cima é um resumo, não o registro.
    private static string Flat(string value) => string.Join(' ', value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    private static string Moment(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC";

    private static string Who(ReadinessAnswer answer) => string.IsNullOrWhiteSpace(answer.Who) ? "quem respondeu: Sem dado" : $"quem respondeu: {Flat(answer.Who)}";

    internal static string OwnerLabel(string owner) => owner switch
    {
        ReadinessOwners.Analyst => "analista de negócio",
        ReadinessOwners.Customer => "cliente",
        ReadinessOwners.Documentation => "documentação",
        ReadinessOwners.SystemOwner => "time dono do sistema",
        _ => "outra fonte"
    };

    internal static string StateLabel(ReadinessRound round) => round.State switch
    {
        ReadinessStates.Blocked => $"Impedida ({round.Questions.Count(question => question is { Blocking: true, Status: ReadinessQuestionStatuses.Open })} pergunta(s) obrigatória(s) sem resposta)",
        ReadinessStates.Implementable => "Implementável",
        ReadinessStates.NoImpact => "Sem sinal de impacto",
        _ => "Não avaliada"
    };

    private static string StatusLabel(string status) => status switch
    {
        ReadinessQuestionStatuses.Open => "aberta",
        ReadinessQuestionStatuses.Answered => "respondida",
        ReadinessQuestionStatuses.Resolved => "o ticket passou a dizer",
        ReadinessQuestionStatuses.Dismissed => "dispensada",
        _ => status
    };

    private static string TriggerLabel(string trigger) => trigger switch
    {
        ReadinessTriggers.Initial => "primeira avaliação",
        ReadinessTriggers.Reevaluate => "reavaliação",
        ReadinessTriggers.Answer => "resposta registrada",
        ReadinessTriggers.Dismiss => "pergunta dispensada",
        ReadinessTriggers.Model => "perguntas sugeridas pelo modelo",
        ReadinessTriggers.Merge => "junção de respostas feitas ao mesmo tempo",
        _ => trigger
    };
}

/// <summary>
/// Duas rodadas de mesmo número e conteúdo diferente (duas pessoas responderam ao mesmo tempo, cada uma na sua cópia) viram uma só na leitura, igual em qualquer
/// máquina: as perguntas são unidas pelo id, as respostas somadas e uma pergunta fechada em uma das cópias continua fechada. Os arquivos originais não são mexidos.
/// </summary>
public static class ReadinessMerge
{
    public static ReadinessRound Merge(IReadOnlyList<ReadinessRound> fork)
    {
        var ordered = fork.OrderBy(round => round.At).ThenBy(round => round.Hash, StringComparer.Ordinal).ToList();
        var basis = ordered[^1];
        var ids = ordered.SelectMany(round => round.Questions).Select(question => question.Id).Distinct(StringComparer.Ordinal).ToList();
        var questions = ids.Select(id => MergeQuestion(ordered.SelectMany(round => round.Questions.Where(question => question.Id == id)).ToList())).ToList();
        var blocking = questions.Count(question => question is { Blocking: true, Status: ReadinessQuestionStatuses.Open });
        var state = blocking > 0 ? ReadinessStates.Blocked : basis.State == ReadinessStates.Blocked ? ReadinessStates.Implementable : basis.State;
        var merged = basis with
        {
            At = ordered.Max(round => round.At),
            Trigger = ReadinessTriggers.Merge,
            Actor = "Spock",
            State = state,
            Questions = questions,
            Opened = [.. ordered.SelectMany(round => round.Opened).Distinct(StringComparer.Ordinal)],
            Closed = [.. ordered.SelectMany(round => round.Closed).Distinct(StringComparer.Ordinal)],
            Hash = ""
        };
        return merged with { Hash = ReadinessHash.Of(merged) };
    }

    private static ReadinessQuestion MergeQuestion(IReadOnlyList<ReadinessQuestion> versions)
    {
        var closed = versions.Where(question => question.Status != ReadinessQuestionStatuses.Open)
            .OrderBy(question => question.Status == ReadinessQuestionStatuses.Answered ? 0 : 1).ThenBy(question => question.ClosedInRound ?? int.MaxValue).FirstOrDefault();
        var answers = versions.SelectMany(question => question.Answers)
            .GroupBy(answer => (answer.At, answer.Kind, answer.Text, answer.Who)).Select(group => group.First()).OrderBy(answer => answer.At).ToList();
        var basis = closed ?? versions[0];
        return basis with { Answers = answers };
    }
}
