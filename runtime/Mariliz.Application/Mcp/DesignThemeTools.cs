using System.Text;
using System.Text.Json.Nodes;
using Mariliz.Application.Design;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Mcp;

// A identidade visual de um projeto de referência que a pessoa já autorizou no Spock (o painel da própria empresa, por exemplo):
// o agente cria a interface do projeto novo com os mesmos tokens, em vez de adivinhar cores e raios. Só leitura dos arquivos de
// estilo do projeto de referência; nada é copiado para fora do que o agente grava.
public sealed class DesignThemeTools(Func<WorkspaceAuthorizer> workspaces, IProjectFilesFactory files, string workingDirectory,
    IReadOnlySet<string> scope, IAuditLog? audit = null)
{
    public const string ReadTool = "spock_design_theme_read";
    private const int MaxArgument = 200;
    private const int PreviewTokens = 12;

    public static readonly McpToolInfo Read = new(
        ReadTool, "Ler a identidade visual de um projeto de referência",
        "Lê, dos arquivos de estilo de um projeto de referência já autorizado no Spock, as variáveis CSS do tema (cor de marca, " +
        "superfícies, texto, bordas, raios, fontes, tema claro e escuro) e devolve um theme.css pronto para o projeto novo. Só leitura.",
        new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                ["reference"] = new JsonObject
                {
                    ["type"] = "string",
                    ["description"] = "Nome ou id do projeto de referência, como em spock_list_projects."
                }
            },
            ["required"] = new JsonArray("reference"),
            ["additionalProperties"] = false
        },
        OutputSchema: SessionToolSchemas.DesignThemeRead());

    public IReadOnlyList<McpTool> Tools() => [McpTool.Structured(Read, ReadAsync)];

    private Task<McpReply> ReadAsync(McpCall call)
    {
        var name = McpArguments.Text(call.Arguments, "reference", MaxArgument) ?? throw new McpToolException("Informe o projeto de referência.");
        var authorizer = workspaces();
        var project = new McpProjectResolver(authorizer, workingDirectory, scope).Resolve(name);
        if (!authorizer.TryGetRoot(project.ProjectId, out var root)) throw new McpToolException("O projeto de referência não está autorizado no Spock.", McpErrorCodes.ProjectNotAuthorized);

        var theme = DesignThemeReader.Read(files.Open(root));
        Audit(project.ProjectId, call.Client, theme?.Base.Count ?? 0);
        if (theme is null)
            return Task.FromResult(new McpReply($"O projeto {project.DisplayName} não tem variáveis CSS de tema que o Spock reconheça (procurei arquivos .css, .scss e .less com --nome: valor em :root ou html). Pergunte à pessoa as cores e o estilo, em vez de inventar.",
                new JsonObject
                {
                    ["projectId"] = project.ProjectId, ["name"] = project.DisplayName, ["found"] = false, ["source"] = null, ["colorScheme"] = null,
                    ["brand"] = null, ["radius"] = null, ["fonts"] = new JsonArray(), ["variants"] = new JsonArray(),
                    ["tokens"] = new JsonObject { ["base"] = 0, ["variants"] = 0 }, ["css"] = null
                }));

        var text = new StringBuilder($"Identidade visual de {project.DisplayName}, lida de {theme.Source}.\n\n");
        text.Append($"- Tema padrão: {(theme.ColorScheme ?? "não declarado")}{(theme.Variants.Count > 0 ? $"; variantes: {string.Join(", ", theme.Variants.Keys)}" : "")}\n");
        text.Append($"- Cor de marca: {theme.Brand ?? "não encontrada"}\n");
        text.Append($"- Raio: {theme.Radius ?? "não declarado"}\n");
        if (theme.Fonts.Count > 0) text.Append($"- Fonte: {theme.Fonts[0]}\n");
        text.Append($"- {theme.Base.Count} variáveis no tema padrão e {theme.Variants.Sum(variant => variant.Value.Count)} nas variantes.\n\n");
        var css = DesignThemeReader.Css(theme);
        text.Append("## theme.css para o projeto novo\n\n```css\n").Append(css).Append("```\n\n");
        text.Append("""
            ## Como usar

            - Grave o bloco acima em um arquivo de tema do projeto novo e use as variáveis (var(--nome)) em todo componente; não escreva cor, raio ou fonte direto.
            - Ofereça o tema padrão e as variantes com uma alternância que guarde a escolha; respeite prefers-color-scheme quando nada estiver guardado.
            - Isto é só a identidade (tokens). Não copie componentes nem código do projeto de referência: reimplemente.
            - Confira o contraste do texto sobre a cor de marca antes de usar.
            """);
        return Task.FromResult(new McpReply(text.ToString(), new JsonObject
        {
            ["projectId"] = project.ProjectId, ["name"] = project.DisplayName, ["found"] = true, ["source"] = theme.Source, ["colorScheme"] = theme.ColorScheme,
            ["brand"] = theme.Brand, ["radius"] = theme.Radius, ["fonts"] = McpSchema.StringArray(theme.Fonts), ["variants"] = McpSchema.StringArray(theme.Variants.Keys),
            ["tokens"] = new JsonObject { ["base"] = theme.Base.Count, ["variants"] = theme.Variants.Sum(variant => variant.Value.Count) },
            ["css"] = css
        }));
    }

    private void Audit(string projectId, string? client, int items)
    {
        if (audit is null) return;
        var detail = new JsonObject { ["projectId"] = projectId, ["tool"] = ReadTool, ["items"] = items, ["paths"] = new JsonArray(), ["files"] = 0 };
        if (client is not null) detail["client"] = client;
        audit.Record(ProjectContextTools.ReadAction, detail);
    }
}
