using System.Text;
using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Mcp;

// T4 no modo Sessão: o agente escreve o plano de testes da avaliação do sistema e confere aqui. Nada chama modelo, nada abre a
// aplicação e nada executa: a pessoa revisa, edita e aprova o plano na tela Qualidade, e só ela manda rodar.
public sealed class AssessmentPlanTools(Func<WorkspaceAuthorizer> workspaces, IProjectFilesFactory files, string workingDirectory,
    IReadOnlySet<string> scope, IAuditLog? audit = null)
{
    public const string PrepareTool = "spock_assessment_plan_prepare";
    public const string CheckTool = "spock_assessment_plan_check";
    private const int MaxArgument = 200;

    private static readonly JsonObject ProjectOnly = new()
    {
        ["type"] = "object",
        ["properties"] = new JsonObject
        {
            ["project"] = new JsonObject
            {
                ["type"] = "string",
                ["description"] = "Nome ou id do projeto, como em spock_list_projects. Sem ele, vale o projeto da pasta atual."
            }
        },
        ["additionalProperties"] = false
    };

    public static readonly McpToolInfo Prepare = new(
        PrepareTool, "Preparar o plano de testes da avaliação do sistema",
        "Para o agente escrever o plano de testes de ponta a ponta sem que o Spock chame modelo: devolve o vocabulário fechado de passos " +
        "e de localizadores, as regras do plano, um exemplo e onde gravá-lo. Só leitura: nada é executado nem aberto.",
        ProjectOnly.DeepClone().AsObject(),
        OutputSchema: SessionToolSchemas.AssessmentPlanPrepare());

    public static readonly McpToolInfo Check = new(
        CheckTool, "Conferir o plano de testes da avaliação do sistema",
        "Confere o plano que o agente gravou no projeto com o mesmo validador que o Spock usa na tela: devolve cada problema, com o " +
        "caminho do campo. Só leitura. A pessoa revisa e aprova o plano no Spock; o agente não executa.",
        ProjectOnly.DeepClone().AsObject(),
        OutputSchema: SessionToolSchemas.AssessmentPlanCheck());

    public IReadOnlyList<McpTool> Tools() => [McpTool.Structured(Prepare, PrepareAsync), McpTool.Structured(Check, CheckAsync)];

    private Task<McpReply> PrepareAsync(McpCall call)
    {
        var (project, projectFiles, root) = Open(call);
        var existing = AssessmentPlanProposals.Read(projectFiles);
        var path = FullPath(root, projectFiles);
        var guide = Guide(path);
        var text = new StringBuilder($"Plano de testes da avaliação do sistema de {project.DisplayName}. O Spock não chama modelo aqui: você escreve o plano, o Spock confere e a pessoa revisa, edita e aprova na tela Qualidade. Quem manda executar é ela.\n\n");
        text.Append(guide);
        if (existing is not null)
            text.Append($"\n\nJá existe um plano gravado ({(existing.Valid ? "passa na conferência" : $"{existing.Problems.Count} problema(s)")}). Gravar de novo o substitui.");

        Audit(project.ProjectId, PrepareTool, call.Client, existing?.Plan?.Scenarios.Count ?? 0);
        return Task.FromResult(new McpReply(text.ToString(), new JsonObject
        {
            ["projectId"] = project.ProjectId, ["name"] = project.DisplayName, ["planPath"] = path,
            ["stepKinds"] = McpSchema.StringArray(StepKinds.All), ["locatorKinds"] = McpSchema.StringArray(LocatorKinds.All),
            ["roles"] = McpSchema.StringArray(LocatorKinds.Roles), ["keys"] = McpSchema.StringArray(PlanKeys.All),
            ["existing"] = existing is null ? null : new JsonObject
            {
                ["valid"] = existing.Valid, ["scenarios"] = existing.Plan?.Scenarios.Count ?? 0, ["problems"] = existing.Problems.Count
            },
            ["guide"] = guide
        }));
    }

    private Task<McpReply> CheckAsync(McpCall call)
    {
        var (project, projectFiles, root) = Open(call);
        var proposal = AssessmentPlanProposals.Read(projectFiles);
        var path = FullPath(root, projectFiles);
        Audit(project.ProjectId, CheckTool, call.Client, proposal?.Problems.Count ?? 0);
        if (proposal is null)
            return Task.FromResult(new McpReply($"Nenhum plano gravado em {path}. Grave o arquivo no formato de {PrepareTool} e chame de novo.",
                new JsonObject
                {
                    ["projectId"] = project.ProjectId, ["name"] = project.DisplayName, ["found"] = false, ["path"] = path, ["valid"] = false,
                    ["scenarios"] = null, ["steps"] = null, ["writes"] = null, ["problems"] = new JsonArray()
                }));

        var scenarios = proposal.Plan?.Scenarios;
        var text = new StringBuilder(proposal.Valid
            ? $"O plano passa na conferência: {scenarios!.Count} cenário(s), {scenarios.Sum(scenario => scenario.Steps.Count)} passo(s)."
            : $"O plano não passa: {proposal.Problems.Count} problema(s).");
        foreach (var problem in proposal.Problems.Take(20))
            text.Append($"\n- {problem.Where}: {problem.Message} ({problem.Code})");
        if (proposal.Problems.Count > 20) text.Append($"\n- e mais {proposal.Problems.Count - 20}; corrija estes e confira de novo.");
        text.Append(proposal.Valid
            ? "\nA pessoa revisa e aprova o plano na tela Qualidade, em Avaliações do sistema. Não há o que executar daqui."
            : "\nCorrija o arquivo e confira de novo.");
        return Task.FromResult(new McpReply(text.ToString(), new JsonObject
        {
            ["projectId"] = project.ProjectId, ["name"] = project.DisplayName, ["found"] = true, ["path"] = path, ["valid"] = proposal.Valid,
            ["scenarios"] = scenarios?.Count, ["steps"] = scenarios?.Sum(scenario => scenario.Steps.Count),
            ["writes"] = scenarios?.Sum(scenario => scenario.Writes?.Count ?? 0),
            ["problems"] = new JsonArray(proposal.Problems.Select(problem => (JsonNode)new JsonObject
            {
                ["code"] = problem.Code, ["where"] = problem.Where, ["message"] = problem.Message
            }).ToArray())
        }));
    }

    private static string Guide(string path) => $$"""
        ## Como escrever o plano

        Grave um arquivo JSON em {{path}} e chame {{CheckTool}}. O plano segue o contrato "{{PlanContract.Version}}": uma lista de cenários, cada um com id, título e passos. Os campos são exatamente estes; campo desconhecido recusa o plano inteiro.

        ```json
        {
          "contract": "{{PlanContract.Version}}",
          "scenarios": [
            {
              "id": "abrir-painel",
              "title": "Abrir o painel",
              "steps": [
                { "kind": "open", "path": "/" },
                { "kind": "wait_visible", "target": { "by": "role", "role": "heading", "value": "Painel" } }
              ],
              "writes": []
            }
          ]
        }
        ```

        ## Vocabulário fechado

        - Passos que agem: {{string.Join(", ", StepKinds.All.Where(kind => !StepKinds.IsExpectation(kind)))}}.
        - Expectativas (o que o cenário afirma): {{string.Join(", ", StepKinds.All.Where(StepKinds.IsExpectation))}}.
        - Localizador: "by" é {{string.Join(", ", LocatorKinds.All)}}. Com "role", informe também "role" ({{string.Join(", ", LocatorKinds.Roles)}}); "value" é o nome acessível, o texto do rótulo ou o identificador de teste. Seletor CSS e posição não existem.
        - Teclas de "press": {{string.Join(", ", PlanKeys.All)}}.

        ## Testes de API (passo "request")

        O Spock chama a API da própria aplicação, sem navegador, com a mesma guarda de rede. O passo é fechado:

        ```json
        { "kind": "request", "method": "GET", "path": "/api/pedidos?pagina=1", "status": 200,
          "shape": [ { "path": "$", "type": "array" }, { "path": "0.id", "type": "number" } ] }
        ```

        - "method" é GET, HEAD, POST, PUT, PATCH ou DELETE; "path" começa na raiz da origem (consulta é aceita, fragmento não); "status" é o código esperado.
        - "shape" confere só o tipo do corpo JSON da resposta em cada caminho (propriedades separadas por ponto, índices de lista como número, "$" para a raiz); tipos: {{string.Join(", ", ApiPlan.ShapeTypes)}}. O corpo da resposta nunca é gravado.
        - POST, PUT, PATCH e DELETE só valem se o cenário os declara em "writes" com método e caminho exatos (sem consulta), e a pessoa confirma o cenário antes de rodar.
        - "body" (só em escrita) é JSON em uma linha. A credencial entra pelos marcadores {{ApiPlan.Placeholders[0]}} e {{ApiPlan.Placeholders[1]}} dentro das aspas, ou por "auth": "{{ApiPlan.BasicAuth}}" (usuário e senha de teste na autenticação básica). Nunca escreva a senha.
        - Um cenário que começa com "request" é só de API (todos os passos são "request"). Para misturar com a tela, comece com "open".

        ## Acessibilidade (passo "a11y")

        O Spock confere regras de acessibilidade da página aberta, e quem decide cada regra é o motor, não um modelo. O passo vale como expectativa e reprova o cenário se alguma regra conferida não for atendida:

        ```json
        { "kind": "a11y" }
        { "kind": "a11y", "text": "button-name" }
        ```

        - Sem "text", o passo confere todas as regras; com "text", uma só, entre: {{string.Join(", ", A11yRules.All)}}.
        - Ponha o passo depois de uma expectativa que mostre a tela já carregada (wait_visible ou wait_text): ele lê a página no instante em que roda.
        - Só vê o que o retrato de acessibilidade da página mostra (papel, nome e nível dos elementos). Contraste, teclado, foco e idioma não são conferidos: nenhuma violação achada não quer dizer que a página é acessível.

        ## Regras

        - Todo cenário começa com "open" (ou "request", se for só de API) e termina afirmando algo (wait_visible, wait_text, wait_url, wait_response, console_clean, request ou a11y). Abrir a página não prova que ela funciona.
        - Caminhos são a partir da raiz da aplicação, como /pedidos: nada de endereço completo, "//", consulta ou fragmento (nos passos wait_url e wait_response).
        - Credencial: nunca escreva usuário nem senha. No passo "fill", use "secret": "username" ou "password"; a pessoa informa os valores na tela e eles ficam só na memória do motor.
        - Escrita (POST, PUT, PATCH, DELETE) só é permitida se o cenário a declara em "writes", com método e caminho exatos, e a pessoa confirma o cenário antes de rodar. Prefira cenários que só leem.
        - Limites: até {{PlanValidator.MaxScenarios}} cenários, {{PlanValidator.MaxSteps}} passos por cenário e {{PlanValidator.MaxWrites}} escritas declaradas por cenário.
        - Ids de cenário usam letras minúsculas, números e hífen.
        - Não execute nada nem abra a aplicação por este caminho: o plano é só uma proposta até a pessoa aprová-lo.
        """;

    // Caminho completo: a sessão do agente pode estar aberta em outra pasta, e um caminho relativo iria parar lá.
    private static string FullPath(string root, IProjectFiles projectFiles) =>
        Path.Combine(root, AssessmentPlanProposals.PathIn(projectFiles).Replace('/', Path.DirectorySeparatorChar));

    private (AuthorizedProject Project, IProjectFiles Files, string Root) Open(McpCall call)
    {
        var authorizer = workspaces();
        var project = new McpProjectResolver(authorizer, workingDirectory, scope).Resolve(McpArguments.Text(call.Arguments, "project", MaxArgument));
        if (!authorizer.TryGetRoot(project.ProjectId, out var root)) throw new McpToolException("O projeto não está autorizado no Spock.", McpErrorCodes.ProjectNotAuthorized);
        return (project, files.Open(root), root);
    }

    private void Audit(string projectId, string tool, string? client, int items)
    {
        if (audit is null) return;
        var detail = new JsonObject { ["projectId"] = projectId, ["tool"] = tool, ["items"] = items, ["paths"] = new JsonArray(), ["files"] = 0 };
        if (client is not null) detail["client"] = client;
        audit.Record(ProjectContextTools.ReadAction, detail);
    }
}
