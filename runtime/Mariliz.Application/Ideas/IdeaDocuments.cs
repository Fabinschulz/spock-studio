using System.Text;
using System.Text.Json.Nodes;
using Mariliz.Application.Design;
using Mariliz.Core.Policy;
using static Mariliz.Application.Ideas.IdeaChecks;

namespace Mariliz.Application.Ideas;

// Documentos para gente e para agentes lerem: cada item mantém o id, então histórias e componentes apontam para os requisitos.
internal static class IdeaDocuments
{
    public const string SpecificationName = "especificacao.md";
    public const string ArchitectureName = "arquitetura.md";
    public const string BacklogName = "backlog.md";

    // Na pasta que o projeto usa (.spock/arquitetura, ou .mariliz/arquitetura num projeto configurado antes da troca de nome).
    public static string SpecificationFile(HarnessNaming naming) => naming.ArchitectureFolder + "/" + SpecificationName;
    public static string ArchitectureFile(HarnessNaming naming) => naming.ArchitectureFolder + "/" + ArchitectureName;
    public static string BacklogFile(HarnessNaming naming) => naming.ArchitectureFolder + "/" + BacklogName;
    public static IReadOnlyList<string> Files(HarnessNaming naming) => [SpecificationFile(naming), ArchitectureFile(naming), BacklogFile(naming)];

    // O escopo validado, em JSON: o esqueleto do projeto lê daqui o que criar, sem reinterpretar prosa.
    public const string ScopeName = "escopo.json";
    public static string ScopeFile(HarnessNaming naming) => naming.ArchitectureFolder + "/" + ScopeName;

    // A decisão de design system, em JSON: o prompt do agente, a regra do Harness, o esqueleto e o juiz de interface leem daqui.
    public const string InterfaceName = "interface.json";
    public static string InterfaceFile(HarnessNaming naming) => naming.ArchitectureFolder + "/" + InterfaceName;

    // Fim de linha fixo: o mesmo documento dá o mesmo hash, e o mesmo plano, em qualquer sistema.
    public static IReadOnlyList<(string Path, string Content)> Render(IdeaArtifacts artifacts, HarnessNaming naming, InterfaceLayout? layout = null,
        InterfaceTheme? theme = null)
    {
        var documents = new List<(string Path, string Content)>
        {
            (SpecificationFile(naming), Specification(artifacts.Idea, artifacts.Specification!, artifacts.Scope).ReplaceLineEndings("\n")),
            (ArchitectureFile(naming), Architecture(artifacts.Architecture!, layout, theme).ReplaceLineEndings("\n")),
            (BacklogFile(naming), Backlog(artifacts.Backlog!).ReplaceLineEndings("\n"))
        };
        if (artifacts.Scope is { } scope)
            documents.Add((ScopeFile(naming), scope.ToJson().ToJsonString(new System.Text.Json.JsonSerializerOptions
            {
                WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            }).ReplaceLineEndings("\n") + "\n"));
        // Um arquivo só para a decisão de interface: o design system (o que a pessoa aprovou) e o formato (o que o Spock analisou do escopo).
        var decision = InterfaceDecision.From(artifacts.Architecture?["designSystem"] as JsonObject);
        if (decision is not null || layout is not null)
        {
            var node = decision is null
                ? new JsonObject { ["accessibilityRequired"] = false }
                : (decision with { AccessibilityRequired = InterfaceChecks.QualityRequirementIds(artifacts.Specification ?? new JsonObject()).Count > 0, Theme = theme }).ToJson();
            if (layout is not null) node["layout"] = layout.ToJson();
            documents.Add((InterfaceFile(naming), node.ToJsonString(new System.Text.Json.JsonSerializerOptions
            {
                WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            }).ReplaceLineEndings("\n") + "\n"));
        }
        return documents;
    }

    private static string Specification(string idea, JsonObject spec, ProjectScope? scope)
    {
        var text = new StringBuilder();
        text.Append("# ").AppendLine(Text(spec, "title")).AppendLine();
        text.AppendLine("Especificação gerada a partir de uma ideia no Spock Studio e aprovada etapa por etapa.").AppendLine();
        text.AppendLine("## Ideia").AppendLine().AppendLine(idea.Trim()).AppendLine();
        if (scope is not null) text.Append(ScopeText.Markdown(scope));
        text.AppendLine("## Problema").AppendLine().AppendLine(Text(spec, "problem")).AppendLine();
        Bullets(text, "Usuários", Strings(spec, "users"));
        Bullets(text, "Objetivos", Strings(spec, "goals"));
        Bullets(text, "Requisitos", Objects(spec, "requirements").Select(item => $"**{Text(item, "id")}** ({Text(item, "priority")}): {Text(item, "text")}"));
        Bullets(text, "Requisitos não funcionais", Objects(spec, "nonFunctional").Select(item => $"**{Text(item, "id")}**: {Text(item, "text")}"));
        Bullets(text, "Fora do escopo", Strings(spec, "outOfScope"));
        Bullets(text, "Perguntas em aberto", Strings(spec, "openQuestions"));
        return Lf(text);
    }

    private static string Architecture(JsonObject architecture, InterfaceLayout? layout, InterfaceTheme? theme)
    {
        var text = new StringBuilder();
        text.AppendLine("# Arquitetura").AppendLine();
        text.Append("**Estilo:** ").AppendLine(Text(architecture, "style")).AppendLine();
        text.AppendLine(Text(architecture, "summary")).AppendLine();
        Bullets(text, "Componentes", Objects(architecture, "components").Select(item =>
            $"**{Text(item, "id")} {Text(item, "name")}**: {Text(item, "responsibility")} Atende a {string.Join(", ", Strings(item, "requirements"))}."));
        // O documento é o que fica: quem lê depois vê o critério, o que foi descartado e o trade-off de cada escolha.
        Bullets(text, "Stack", Objects(architecture, "stack").Select(StackLine));
        Bullets(text, "Fatores da escolha", Objects(architecture, "factors").Select(item =>
            $"**{Text(item, "id")}** ({Text(item, "criterion")}, favorece {Text(item, "favors")}): {Text(item, "fact")}"));
        if (InterfaceDecision.From(architecture["designSystem"] as JsonObject) is { } design)
            Bullets(text, "Design system", theme is null ? [DesignSystemLine(design)] : [DesignSystemLine(design), ThemeLine(theme)]);
        if (layout is not null) Bullets(text, "Formato da interface", InterfaceLayoutGuidance.ArchitectureLines(layout));
        Bullets(text, "Dados", Strings(architecture, "data"));
        Bullets(text, "Integrações", Strings(architecture, "integrations"));
        Bullets(text, "Riscos", Objects(architecture, "risks").Select(item => $"{Text(item, "text")} Mitigação: {Text(item, "mitigation")}"));
        Bullets(text, "Decisões", Objects(architecture, "decisions").Select(item => $"**{Text(item, "title")}**: {Text(item, "choice")}. {Text(item, "reason")}"));
        return Lf(text);
    }

    // "escolha. motivo" abre a linha: ArchitectureDocuments lê a escolha até o primeiro ponto seguido de espaço.
    private static string StackLine(JsonObject item)
    {
        var line = new StringBuilder($"**{Text(item, "area")}**: {Text(item, "choice")}. {Text(item, "reason")}");
        if (Text(item, "question") is { Length: > 0 } question)
            line.Append($" Critério: pergunta {question} do catálogo, opção {Text(item, "option")}, fatores {string.Join(", ", Strings(item, "factors"))}.");
        if (Strings(item, "requirements") is { Count: > 0 } requirements)
            line.Append($" Atende a {string.Join(", ", requirements)}.");
        var alternatives = Objects(item, "alternatives").Select(alternative => $"{Text(alternative, "choice")} ({Text(alternative, "whyNot")})").ToList();
        if (alternatives.Count > 0) line.Append($" Descartado: {string.Join("; ", alternatives)}.");
        if (Text(item, "tradeoffs") is { Length: > 0 } tradeoffs) line.Append($" Trade-off: {tradeoffs}");
        if (Text(item, "exception") is { Length: > 0 } exception) line.Append($" Exceção: {exception}");
        return line.ToString();
    }

    private static string ThemeLine(InterfaceTheme theme) =>
        $"Tema escolhido pela pessoa: {theme.Name}{(theme.Brand is null ? "" : $", com a cor de marca {theme.Brand}")}; modo {theme.Mode}, " +
        $"densidade {theme.Density}, raio de {theme.Radius}px. As cores estão em interface.json e só entram no código pelo arquivo de tema.";

    private static string DesignSystemLine(InterfaceDecision design)
    {
        var line = new StringBuilder(design.Choice switch
        {
            DesignSystemChoices.Kit => $"**{DesignSystemChoices.KitPackage}**: o design system da organização (MUI, tema claro e escuro, fonte Lato).",
            DesignSystemChoices.Other => $"**Outra identidade**: {design.Identity}.",
            _ => "**Sem design system.**"
        });
        if (design.Reason.Length > 0) line.Append(" Motivo: ").Append(design.Reason);
        if (design.Requirements.Count > 0) line.Append(" Atende a ").Append(string.Join(", ", design.Requirements)).Append('.');
        if (design.Verification is { Length: > 0 } verification) line.Append(" Como se prova: ").Append(verification);
        return line.ToString();
    }

    private static string Backlog(JsonObject backlog)
    {
        var text = new StringBuilder();
        text.AppendLine("# Backlog").AppendLine();
        foreach (var epic in Objects(backlog, "epics"))
        {
            text.Append("## ").Append(Text(epic, "id")).Append(' ').AppendLine(Text(epic, "title")).AppendLine();
            foreach (var story in Objects(epic, "stories"))
            {
                text.Append("### ").Append(Text(story, "id")).Append(' ').AppendLine(Text(story, "title")).AppendLine();
                text.Append("Requisitos: ").Append(string.Join(", ", Strings(story, "requirements")))
                    .Append(". Estimativa: ").Append(Text(story, "estimate")).AppendLine(".").AppendLine();
                foreach (var criterion in Strings(story, "acceptance")) text.Append("- [ ] ").AppendLine(criterion);
                text.AppendLine();
            }
        }
        return Lf(text).TrimEnd() + "\n";
    }

    private static void Bullets(StringBuilder text, string title, IEnumerable<string> items)
    {
        var list = items.ToList();
        if (list.Count == 0) return;
        text.Append("## ").AppendLine(title).AppendLine();
        foreach (var item in list) text.Append("- ").AppendLine(item);
        text.AppendLine();
    }

    // AppendLine usa \r\n no Windows: o documento gravado e o hash dele seriam outros em cada sistema.
    private static string Lf(StringBuilder text) => text.ToString().Replace("\r\n", "\n");
}
