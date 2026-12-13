using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Protocol;
using Mariliz.Application.Registry;
using Mariliz.Application.Workspace;
using static Mariliz.Application.Mcp.McpSchema;

namespace Mariliz.Application.Mcp;

/// <summary>
/// DD-PB-6: o agente da IDE sugere um conhecimento do projeto, e só sugere. A ferramenta cria um candidato na pasta de dados: ele não
/// chega a nenhum contexto, não escreve no projeto e não muda política. Quem aprova, edita ou recusa é a pessoa, na tela
/// Conhecimento. A conferência é a do registro (âncora existe, sem segredo, não duplicado); aqui entra só o que é próprio de quem
/// propõe pelo MCP: o limite de candidatos que esperam a pessoa e a origem registrada como inferida.
/// </summary>
public sealed class KnowledgeProposeTool(Func<WorkspaceAuthorizer> workspaces, Func<WorkspaceAuthorizer, KnowledgeRegistryService> registry,
    string workingDirectory, IReadOnlySet<string> scope)
{
    public const string Name = "spock_knowledge_propose";
    public const string IdeSource = "ide";

    // Um agente em laço não enche a fila de revisão da pessoa: acima disto, a ferramenta recusa até que ela decida alguns.
    public const int MaxPendingFromIde = 20;
    private const int MaxArgument = 200;

    private static readonly JsonObject InputSchema = new()
    {
        ["type"] = "object",
        ["properties"] = new JsonObject
        {
            ["project"] = new JsonObject
            {
                ["type"] = "string",
                ["description"] = "Nome ou id do projeto, como em spock_list_projects. Sem ele, vale o projeto da pasta atual."
            },
            ["kind"] = new JsonObject
            {
                ["type"] = "string",
                ["enum"] = StringArray(KnowledgeKinds.All),
                ["description"] = "pattern (como o projeto resolve algo), known-problem (um defeito ou armadilha que se repete), " +
                                  "business-rule (uma regra do negócio que o código cumpre) ou convention (um costume de escrita ou de organização)."
            },
            ["title"] = new JsonObject
            {
                ["type"] = "string",
                ["maxLength"] = KnowledgeRegistryService.MaxTitle,
                ["description"] = "O assunto em uma linha."
            },
            ["text"] = new JsonObject
            {
                ["type"] = "string",
                ["maxLength"] = KnowledgeRegistryService.MaxText,
                ["description"] = "O que vale para este projeto, com as suas palavras e sem copiar texto de tarefas, de documentos externos nem segredos."
            },
            ["anchors"] = new JsonObject
            {
                ["type"] = "array",
                ["minItems"] = 1,
                ["maxItems"] = KnowledgeRegistryService.MaxAnchors,
                ["items"] = new JsonObject { ["type"] = "string" },
                ["description"] = "Arquivos ou pastas do projeto a que o conhecimento se refere, como caminhos relativos à raiz. Precisam existir."
            }
        },
        ["required"] = new JsonArray("kind", "title", "text", "anchors"),
        ["additionalProperties"] = false
    };

    public static readonly McpToolInfo Info = new(
        Name, "Sugerir um conhecimento do projeto",
        "Sugere um conhecimento do projeto (padrão, problema conhecido, regra de negócio ou convenção) ancorado em arquivos que existem. " +
        "Vira só um candidato: não entra em contexto nenhum, não escreve no projeto e não vale nada até a pessoa aprová-lo na tela " +
        "Conhecimento do Spock. Recusa segredo e texto repetido. Use quando perceber algo que valeria lembrar daqui em diante; " +
        "não proponha o que o código já diz sozinho.",
        InputSchema, OutputSchema: OutputSchema(), ReadOnly: false);

    public IReadOnlyList<McpTool> Tools() => [McpTool.Structured(Info, ProposeAsync)];

    public static JsonObject OutputSchema() => Root(new JsonObject
    {
        ["projectId"] = Text("Id da cópia de trabalho (p-)."),
        ["name"] = Text("Nome de exibição do projeto."),
        ["entryId"] = Text("Id do candidato (kn-)."),
        ["kind"] = Enum("O tipo registrado.", [.. KnowledgeKinds.All]),
        ["state"] = Enum("Sempre candidate: a pessoa ainda não aprovou.", KnowledgeStates.Candidate),
        ["classification"] = Enum("inferred: veio de um modelo e continua assim até a pessoa aprovar.", "inferred", "declared"),
        ["anchors"] = Strings("Os arquivos ou pastas ancorados."),
        ["conflictsWith"] = Strings("Ids de conhecimento vivo sobre a mesma âncora, do mesmo tipo e com outro texto; a pessoa decide qual vale."),
        ["pending"] = Count("Candidatos sugeridos por agentes que esperam a pessoa neste projeto, contando este."),
        ["review"] = Text("Onde a pessoa revisa: a tela Conhecimento do projeto, seção Conhecimento aprovado.")
    });

    private Task<McpReply> ProposeAsync(McpCall call)
    {
        var authorizer = workspaces();
        var project = new McpProjectResolver(authorizer, workingDirectory, scope).Resolve(McpArguments.Text(call.Arguments, "project", MaxArgument));
        var service = registry(authorizer);
        var kind = McpArguments.Text(call.Arguments, "kind", MaxArgument) ?? throw new McpToolException("'kind' é obrigatório.");
        var title = McpArguments.Text(call.Arguments, "title", KnowledgeRegistryService.MaxTitle) ?? throw new McpToolException("'title' é obrigatório.");
        var text = McpArguments.Text(call.Arguments, "text", KnowledgeRegistryService.MaxText) ?? throw new McpToolException("'text' é obrigatório.");
        var anchors = Anchors(call.Arguments);

        try
        {
            var waiting = service.List(project.ProjectId, KnowledgeStates.Candidate).Count(item => item.Entry.Origin.Source == IdeSource);
            if (waiting >= MaxPendingFromIde)
                throw new McpToolException(
                    $"Já há {waiting} candidatos sugeridos por agentes esperando a pessoa neste projeto. Peça a ela que revise na tela Conhecimento antes de sugerir mais.",
                    McpErrorCodes.Unavailable);

            // O modelo que escreveu não é conhecido do servidor; o nome da IDE é o que ela disse de si. Com ele preenchido, a
            // classificação nasce inferred e só a aprovação da pessoa a muda.
            var origin = new KnowledgeOrigin(IdeSource, null, string.IsNullOrWhiteSpace(call.Client) ? "agente da IDE" : call.Client);
            var entry = service.Propose(project.ProjectId, kind, title, text, anchors, origin);
            call.ProjectId = project.ProjectId;

            var message = new StringBuilder($"Candidato registrado em {project.DisplayName} ({entry.Id}). Ele ainda não vale nada: a pessoa aprova, edita ou recusa na tela Conhecimento do Spock.");
            if (entry.ConflictsWith.Count > 0)
                message.Append($"\nHá {entry.ConflictsWith.Count} conhecimento(s) sobre a mesma âncora com outro texto; a pessoa vai decidir qual vale.");
            return Task.FromResult(new McpReply(message.ToString(), new JsonObject
            {
                ["projectId"] = project.ProjectId, ["name"] = project.DisplayName, ["entryId"] = entry.Id, ["kind"] = entry.Kind,
                ["state"] = entry.State, ["classification"] = entry.Classification,
                ["anchors"] = StringArray(entry.Anchors.Select(anchor => anchor.Path)),
                ["conflictsWith"] = StringArray(entry.ConflictsWith),
                ["pending"] = waiting + 1,
                ["review"] = "Tela Conhecimento do projeto, seção Conhecimento aprovado."
            }));
        }
        catch (EngineException ex) when (ex.Code.StartsWith("KNOWLEDGE_", StringComparison.Ordinal))
        {
            // As mensagens do registro nunca repetem o texto do segredo; o modelo lê o motivo e corrige o pedido.
            throw new McpToolException(ex.Message);
        }
        catch (ParamException ex)
        {
            throw new McpToolException(ex.Message);
        }
    }

    private static List<string> Anchors(JsonObject arguments)
    {
        if (arguments["anchors"] is not JsonArray array || array.Count == 0)
            throw new McpToolException("'anchors' precisa ser uma lista com ao menos um arquivo ou pasta do projeto.");
        if (array.Count > KnowledgeRegistryService.MaxAnchors)
            throw new McpToolException($"'anchors' aceita até {KnowledgeRegistryService.MaxAnchors} caminhos.");
        var anchors = new List<string>();
        foreach (var node in array)
        {
            if (node is null || node.GetValueKind() != JsonValueKind.String)
                throw new McpToolException("Cada item de 'anchors' precisa ser um caminho em texto.");
            anchors.Add(node.GetValue<string>());
        }

        return anchors;
    }
}
