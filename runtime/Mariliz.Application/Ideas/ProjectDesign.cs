using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Ports;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Ideas;

public sealed record ProjectDesignStage(string Stage, JsonObject? Artifact, IReadOnlyList<IdeaCheck> Checks, bool Valid);

/// <param name="Checks">O que vale para o arquivo inteiro (JSON, tamanho, ideia); cada etapa traz as próprias verificações.</param>
/// <param name="Scope">O escopo que o agente gravou no arquivo (já normalizado); nulo quando não há ou não passou.</param>
public sealed record ProjectDesign(string Path, bool Found, string? Idea, IReadOnlyList<IdeaCheck> Checks, IReadOnlyList<ProjectDesignStage> Stages, bool Valid,
    JsonObject? Scope = null);

// No modo Sessão: o agente da pessoa escreve a ideia, a especificação, a arquitetura e o backlog num arquivo só. O motor
// não chama modelo: confere cada etapa com as mesmas verificações do modo Chave (IdeaChecks), e a pessoa aprova e grava os
// documentos na tela Da ideia ao projeto, pelo mesmo caminho revisado.
public static class ProjectDesigns
{
    public const int MaxCharacters = 128_000;

    public static string PathIn(IProjectFiles files) => HarnessNaming.Detect(files.FileExists, files.DirectoryExists).ProjectDesign;

    public static ProjectDesign Read(IProjectFiles files)
    {
        var path = PathIn(files);
        var text = files.ReadText(path);
        if (text is null) return new(path, false, null, [], [], false);
        if (text.Length > MaxCharacters)
            return Rejected(path, new IdeaCheck("limits", $"O arquivo tem até {MaxCharacters} caracteres", false, null));

        var json = Parse(text);
        if (json is null) return Rejected(path, new IdeaCheck("json", "O arquivo é um objeto JSON", false, null));

        var idea = IdeaChecks.Text(json, "idea");
        var checks = new List<IdeaCheck>
        {
            new("idea", $"Traz a ideia, com {IdeaArchitectService.MinIdea} a {IdeaArchitectService.MaxIdea} caracteres",
                idea.Length is >= IdeaArchitectService.MinIdea and <= IdeaArchitectService.MaxIdea, null)
        };
        var (scope, scopeProblems) = ProjectScope.Parse(json["scope"]);
        if (json["scope"] is not null)
            checks.Add(new("scope", "O escopo (o que criar, o sistema existente e o repositório) é válido", scopeProblems.Count == 0,
                scopeProblems.Count == 0 ? null : string.Join(" ", scopeProblems)));
        var specification = json[IdeaStages.Specification] as JsonObject;
        InterfaceAnalysis.DiscardThemeChoice(json[IdeaStages.Architecture] as JsonObject);
        var stages = IdeaStages.All.Select(stage => Stage(stage, json[stage] as JsonObject, specification, scope)).ToList();
        AttachInterfaceAnalysis(idea, scope, stages, files);
        if (stages.FirstOrDefault(item => item.Stage == IdeaStages.Architecture)?.Artifact is { } architecture) InterfaceAnalysis.AttachTheme(architecture, files);
        return new(path, true, idea.Length > 0 ? idea : null, checks, stages, checks.All(check => check.Passed) && stages.All(stage => stage.Valid), scope?.ToJson());
    }

    // O formato da interface é calculado sozinho do que o agente escreveu e mostrado com as etapas de arquitetura e backlog.
    private static void AttachInterfaceAnalysis(string idea, ProjectScope? scope, List<ProjectDesignStage> stages, IProjectFiles files)
    {
        JsonObject? Of(string stage) => stages.FirstOrDefault(item => item.Stage == stage)?.Artifact;
        var artifacts = new IdeaArtifacts(idea, Of(IdeaStages.Specification), Of(IdeaStages.Architecture), Of(IdeaStages.Backlog), scope);
        if (InterfaceAnalysis.For(artifacts, files) is not { } layout) return;
        foreach (var stage in new[] { IdeaStages.Architecture, IdeaStages.Backlog })
            if (Of(stage) is { } artifact) artifact[InterfaceAnalysis.DerivedKey] = layout.ToJson();
    }

    public static IdeaArtifacts? Artifacts(ProjectDesign design) =>
        design.Idea is null
            ? null
            : new IdeaArtifacts(design.Idea, Artifact(design, IdeaStages.Specification), Artifact(design, IdeaStages.Architecture), Artifact(design, IdeaStages.Backlog),
                ProjectScope.Parse(design.Scope).Scope);

    private static JsonObject? Artifact(ProjectDesign design, string stage) =>
        design.Stages.FirstOrDefault(item => item.Stage == stage)?.Artifact?.DeepClone().AsObject();

    // A arquitetura e o backlog são conferidos contra a especificação do mesmo arquivo: sem ela, os ids citados não existem.
    private static ProjectDesignStage Stage(string stage, JsonObject? artifact, JsonObject? specification, ProjectScope? scope)
    {
        if (artifact is null)
            return new(stage, null, [new IdeaCheck("present", $"O arquivo traz a etapa \"{stage}\" como objeto", false, null)], false);
        var spec = specification ?? new JsonObject();
        IReadOnlyList<IdeaCheck> checks = stage switch
        {
            IdeaStages.Specification => IdeaChecks.Specification(artifact),
            IdeaStages.Architecture => IdeaChecks.Architecture(artifact, spec, scope),
            _ => IdeaChecks.Backlog(artifact, spec)
        };
        return new(stage, artifact, checks, checks.All(check => check.Passed));
    }

    private static ProjectDesign Rejected(string path, IdeaCheck check) => new(path, true, null, [check], [], false);

    private static JsonObject? Parse(string text)
    {
        try
        {
            return JsonNode.Parse(text) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
