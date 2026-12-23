using System.Text.Json.Nodes;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Workspace;
using Mariliz.Core.Text;

namespace Mariliz.Application.Context;

public static class FocusRegionKinds
{
    public const string File = "file";
    public const string Module = "module";
    public const string Knowledge = "knowledge";
}

/// <summary>A região do mapa sobre a qual a pessoa vai perguntar, já conferida.</summary>
/// <param name="Target">O caminho do arquivo, o id do módulo (<c>.</c> é a raiz) ou o id do conhecimento.</param>
public sealed record FocusRegion(string Kind, string Target)
{
    private const int MaxModule = 500;

    public static FocusRegion Of(string kind, string target, string projectRoot)
    {
        if (target.Trim().Length == 0 || target.Any(char.IsControl)) throw Invalid("o alvo está vazio ou tem caracteres de controle.");
        switch (kind)
        {
            case FocusRegionKinds.File:
                var parsed = ContextFocusInput.Parse(target, projectRoot);
                // "123" ou "APP-1" sem pasta lê-se como item de gestão: um arquivo assim se escreve com "./".
                return parsed.IsItem ? throw Invalid("o alvo de um arquivo é o caminho dele.") : new FocusRegion(kind, parsed.Value);
            case FocusRegionKinds.Module:
                return target.Length <= MaxModule && !target.Contains('\\') && !target.Split('/').Contains("..")
                    ? new FocusRegion(kind, target)
                    : throw Invalid("o módulo precisa ser o nome ou a pasta que o mapa usa, sem barra invertida nem '..'.");
            case FocusRegionKinds.Knowledge:
                return Ids.Is(target, "kn-")
                    ? new FocusRegion(kind, target)
                    : throw Invalid("o alvo de um conhecimento é o id dele.");
            default:
                throw Invalid($"'kind' é um de: {FocusRegionKinds.File}, {FocusRegionKinds.Module}, {FocusRegionKinds.Knowledge}.");
        }
    }

    private static EngineException Invalid(string reason) => new("INVALID_ARGUMENT", $"Foco inválido: {reason}");
}

/// <param name="State">Um de <see cref="KnowledgeMapStates"/>: <c>read</c> traz o texto; nos outros ele é nulo.</param>
/// <param name="Characters">O tamanho do texto, que nunca passa de <paramref name="MaxCharacters"/>.</param>
/// <param name="Omitted">Quantos arquivos ligados ao foco o mapa achou e não couberam no texto.</param>
/// <param name="BlindSpots">O que o mapa não vê, como o texto o diz.</param>
/// <param name="Limitations">Os limites e avisos do texto, um por linha dele.</param>
/// <param name="Complete">Falso quando parte do mapa não respondeu e o texto saiu sem ela.</param>
public sealed record FocusText(
    string State, string? Text, int Characters, int MaxCharacters, int Tokens, int Omitted,
    IReadOnlyList<string> BlindSpots, IReadOnlyList<string> Limitations, bool Complete)
{
    public static FocusText Without(string state) => new(state, null, 0, ContextEngine.MaxFocusTextChars, 0, 0, [], [], false);
}

/// <summary>
/// O método <c>context.focus</c>: o texto que abre a pergunta sobre uma região do mapa. Como o impacto do painel, só lê o índice e não liga a
/// inteligência local; e não entra no registro de entregas, porque nada saiu ainda: quem envia é a pessoa, na tela de destino.
/// </summary>
public sealed class ContextFocusService(WorkspaceAuthorizer workspace, IAiRuntime runtime, ContextEngine engine)
{
    public async Task<FocusText> ComposeAsync(string projectId, string kind, string target, CancellationToken ct)
    {
        var region = FocusRegion.Of(kind, target, workspace.RequireRoot(projectId));
        return runtime.Probe() == "ready"
            ? await engine.FocusTextAsync(projectId, region, ct)
            : FocusText.Without(KnowledgeMapStates.Unavailable);
    }

    public static JsonObject ToJson(string projectId, FocusText focus) => new()
    {
        ["projectId"] = projectId,
        ["state"] = focus.State,
        ["text"] = focus.Text,
        ["characters"] = focus.Characters,
        ["maxCharacters"] = focus.MaxCharacters,
        ["tokens"] = focus.Tokens,
        ["omitted"] = focus.Omitted,
        ["complete"] = focus.Complete,
        ["blindSpots"] = new JsonArray(focus.BlindSpots.Select(item => (JsonNode)item).ToArray()),
        ["limitations"] = new JsonArray(focus.Limitations.Select(item => (JsonNode)item).ToArray())
    };
}
