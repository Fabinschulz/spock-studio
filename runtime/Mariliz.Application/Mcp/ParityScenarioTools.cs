using System.Text;
using System.Text.Json.Nodes;
using Mariliz.Application.Analysis.Parity;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Workspace;
using static Mariliz.Application.Mcp.McpSchema;

namespace Mariliz.Application.Mcp;

// O comportamento observado no modo Sessão: o agente escreve os cenários de caixa-preta de um par e confere aqui. Nada chama modelo, nada abre
// aplicação e nada executa: só a pessoa manda rodar, no Spock, e o resultado que conta é o da execução, nunca o que o agente escreveu. O par só
// aparece quando os dois projetos estão no escopo da conexão.
public sealed class ParityScenarioTools(Func<WorkspaceAuthorizer> workspaces, IProjectFilesFactory files, Func<WorkspaceAuthorizer, ModernizationParityReader> reading,
    string workingDirectory, IReadOnlySet<string> scope, IAuditLog? audit = null)
{
    public const string PrepareTool = "spock_parity_scenarios_prepare";
    public const string CheckTool = "spock_parity_scenarios_check";
    private const int MaxArgument = 200;
    private const int MaxListed = 50;

    private static readonly JsonObject Arguments = new()
    {
        ["type"] = "object",
        ["properties"] = new JsonObject
        {
            ["pair"] = new JsonObject
            {
                ["type"] = "string",
                ["description"] = "Id do par de modernização (pair-). Sem ele, vale o par em que o projeto é o moderno."
            },
            ["project"] = new JsonObject
            {
                ["type"] = "string",
                ["description"] = "Nome ou id do projeto moderno, como em spock_list_projects. Sem ele, vale o projeto da pasta atual."
            }
        },
        ["additionalProperties"] = false
    };

    public static readonly McpToolInfo Prepare = new(
        PrepareTool, "Preparar os cenários de comportamento de um par de modernização",
        "Para o agente escrever cenários de caixa-preta que rodam iguais no legado e no moderno: devolve os pares de capacidades que a paridade " +
        "sustenta, o formato, as regras e onde gravar. Só leitura: nada é executado nem aberto.",
        Arguments.DeepClone().AsObject(),
        OutputSchema: PrepareSchema());

    public static readonly McpToolInfo Check = new(
        CheckTool, "Conferir os cenários de comportamento de um par de modernização",
        "Confere os cenários que o agente gravou com o validador do plano de testes, uma vez para cada lado, e diz se cada par de capacidades " +
        "existe na leitura da paridade. Só leitura: a pessoa manda executar no Spock; o agente não executa.",
        Arguments.DeepClone().AsObject(),
        OutputSchema: CheckSchema());

    public IReadOnlyList<McpTool> Tools() => [McpTool.Structured(Prepare, PrepareAsync), McpTool.Structured(Check, CheckAsync)];

    private async Task<McpReply> PrepareAsync(McpCall call)
    {
        var target = Open(call);
        var existing = ParityScenarioProposals.Read(target.Files, target.Pair.Id);
        var report = await ReportAsync(target, call.Ct);
        var sustained = Sustained(report);
        var listed = sustained.Take(MaxListed).ToList();
        var guide = Guide(target.Path, target.Pair.Id);

        var text = new StringBuilder($"Cenários de comportamento do par {target.Pair.Id}, gravados no projeto moderno ({target.Project.DisplayName}). O Spock não chama modelo aqui: você escreve os cenários, o Spock confere, e só a pessoa manda executar nos dois lados.\n\n");
        if (!report.Matching.Valid)
            text.Append("A paridade deste par não está calculada para a revisão atual dos dois índices: os pares de capacidades não puderam ser listados. A pessoa calcula a paridade no Spock.\n\n");
        else if (sustained.Count == 0)
            text.Append("Nenhum par de capacidades sustenta presença no destino: não há o que observar ainda.\n\n");
        else
        {
            text.Append($"Pares de capacidades que a paridade sustenta ({sustained.Count}). Use os ids em legacy e modern:\n");
            foreach (var pair in listed)
                text.Append($"- legado {pair.Legacy.Id} ({Address(pair.Legacy)}) e moderno {pair.Modern.Id} ({Address(pair.Modern)}): cenários verdes nos dois lados {pair.Observed.Passed}, divergentes {pair.Observed.Failed}\n");
            if (sustained.Count > listed.Count) text.Append($"- e mais {sustained.Count - listed.Count} que não couberam nesta resposta.\n");
            text.Append('\n');
        }
        text.Append(guide);
        if (existing is not null)
            text.Append($"\n\nJá existe um arquivo gravado ({(existing.Valid ? "passa na conferência" : $"{existing.Problems.Count} problema(s)")}). Gravar de novo o substitui.");

        Audit(target.Project.ProjectId, PrepareTool, call.Client, listed.Count);
        return new McpReply(text.ToString(), new JsonObject
        {
            ["projectId"] = target.Project.ProjectId, ["name"] = target.Project.DisplayName, ["pairId"] = target.Pair.Id, ["legacyProjectId"] = target.Pair.LegacyProjectId,
            ["scenariosPath"] = target.Path, ["contract"] = ParityScenarioContract.Version, ["routeMarker"] = ParityScenarioContract.RouteMarker,
            ["stepKinds"] = StringArray(StepKinds.All), ["locatorKinds"] = StringArray(LocatorKinds.All),
            ["parityReady"] = report.Matching.Valid,
            ["capabilities"] = new JsonArray([.. listed.Select(pair => (JsonNode)new JsonObject
            {
                [ParityRoles.Legacy] = Capability(pair.Legacy), [ParityRoles.Modern] = Capability(pair.Modern),
                ["passed"] = pair.Observed.Passed, ["failed"] = pair.Observed.Failed
            })]),
            ["omitted"] = sustained.Count - listed.Count,
            ["existing"] = existing is null ? null : new JsonObject
            {
                ["valid"] = existing.Valid, ["scenarios"] = existing.Set?.Scenarios.Count ?? 0, ["problems"] = existing.Problems.Count
            },
            ["guide"] = guide
        });
    }

    private async Task<McpReply> CheckAsync(McpCall call)
    {
        var target = Open(call);
        var proposal = ParityScenarioProposals.Read(target.Files, target.Pair.Id);
        Audit(target.Project.ProjectId, CheckTool, call.Client, proposal?.Problems.Count ?? 0);
        JsonObject Body(bool found, string capabilities, IEnumerable<JsonNode> notes) => new()
        {
            ["projectId"] = target.Project.ProjectId, ["name"] = target.Project.DisplayName, ["pairId"] = target.Pair.Id, ["found"] = found, ["path"] = target.Path,
            ["valid"] = proposal?.Valid ?? false, ["hash"] = proposal?.Hash,
            ["scenarios"] = proposal?.Set?.Scenarios.Count, ["steps"] = proposal?.Set?.Scenarios.Sum(scenario => scenario.Steps.Count),
            ["writes"] = proposal?.Set?.Scenarios.Sum(scenario => scenario.Writes?.Count ?? 0),
            ["capabilities"] = capabilities,
            ["notes"] = new JsonArray([.. notes]),
            ["problems"] = new JsonArray([.. (proposal?.Problems ?? []).Select(problem => (JsonNode)new JsonObject
            {
                ["code"] = problem.Code, ["where"] = problem.Where, ["message"] = problem.Message
            })])
        };

        if (proposal is null)
            return new McpReply($"Nenhum cenário gravado em {target.Path}. Grave o arquivo no formato de {PrepareTool} e chame de novo.", Body(false, CapabilityChecks.NotChecked, []));
        if (!proposal.Valid)
        {
            var failed = new StringBuilder($"Os cenários não passam: {proposal.Problems.Count} problema(s).");
            foreach (var problem in proposal.Problems.Take(20))
                failed.Append($"\n- {problem.Where}: {problem.Message} ({problem.Code})");
            if (proposal.Problems.Count > 20) failed.Append($"\n- e mais {proposal.Problems.Count - 20}; corrija estes e confira de novo.");
            failed.Append("\nCorrija o arquivo e confira de novo.");
            return new McpReply(failed.ToString(), Body(true, CapabilityChecks.NotChecked, []));
        }

        var report = await ReportAsync(target, call.Ct);
        var (capabilities, notes) = Notes(proposal.Set!.Scenarios, report);
        var scenarios = proposal.Set.Scenarios;
        var text = new StringBuilder($"Os cenários passam na conferência: {scenarios.Count} cenário(s), {scenarios.Sum(scenario => scenario.Steps.Count)} passo(s), os mesmos nos dois lados.");
        text.Append(capabilities switch
        {
            CapabilityChecks.NotChecked => "\nOs pares de capacidades não foram conferidos: a paridade deste par não está calculada para a revisão atual dos dois índices.",
            CapabilityChecks.Partial => "\nA leitura da paridade veio cortada: um id que não aparece nela não pôde ser conferido.",
            _ => ""
        });
        foreach (var note in notes)
            text.Append($"\n- {note.Scenario}: {note.Message} ({note.Code})");
        text.Append("\nA pessoa escolhe a avaliação do sistema de cada lado e manda executar no Spock. Não há o que executar daqui, e o que conta é o resultado da execução.");
        return new McpReply(text.ToString(), Body(true, capabilities, notes.Select(note => (JsonNode)new JsonObject
        {
            ["scenario"] = note.Scenario, ["code"] = note.Code, ["message"] = note.Message
        })));
    }

    private static class CapabilityChecks
    {
        public const string Checked = "checked";
        public const string Partial = "partial";
        public const string NotChecked = "not_checked";
    }

    private static class NoteCodes
    {
        public const string LegacyUnknown = "LEGACY_CAPABILITY_UNKNOWN";
        public const string PairNotProposed = "PAIR_NOT_PROPOSED";
        public const string PairNotSustaining = "PAIR_NOT_SUSTAINING";
    }

    private sealed record Note(string Scenario, string Code, string Message);

    private sealed record SustainedPair(ParityCapabilityRef Legacy, ParityCapabilityRef Modern, ParityObserved Observed);

    // Só o par que sustenta presença dá o que validar: um candidato ou um par recusado com cenário verde não valida nada.
    private static List<SustainedPair> Sustained(ParityStateReport report) =>
    [
        .. report.Items
            .SelectMany(item => item.Counterparts.Where(pair => pair.Role == ParityCounterpartRoles.Sustains)
                .Select(pair => new SustainedPair(item.Capability, pair.Modern, pair.Observed ?? new ParityObserved(0, 0))))
            .OrderBy(pair => pair.Observed.Passed + pair.Observed.Failed)
    ];

    /// <summary>O que a leitura da paridade diz de cada par de capacidades citado. Aviso, não recusa: o cenário roda, mas o resultado pode não contar em estado nenhum.</summary>
    private static (string Capabilities, List<Note> Notes) Notes(IReadOnlyList<ParityScenario> scenarios, ParityStateReport report)
    {
        if (!report.Matching.Valid) return (CapabilityChecks.NotChecked, []);
        var items = report.Items.ToDictionary(item => item.Capability.Id, StringComparer.Ordinal);
        var cut = report.Cut.Items > 0;
        var notes = new List<Note>();
        foreach (var scenario in scenarios)
        {
            if (!items.TryGetValue(scenario.Legacy, out var item))
            {
                if (!cut) notes.Add(new Note(scenario.Id, NoteCodes.LegacyUnknown, "A capacidade do legado não existe na leitura atual da paridade: o resultado não conta em estado nenhum."));
                continue;
            }
            var counterpart = item.Counterparts.FirstOrDefault(pair => pair.Modern.Id == scenario.Modern);
            if (counterpart is null)
                notes.Add(new Note(scenario.Id, NoteCodes.PairNotProposed, "O casamento não propõe este par e a pessoa não o confirmou: o resultado não conta em estado nenhum."));
            else if (counterpart.Role != ParityCounterpartRoles.Sustains)
                notes.Add(new Note(scenario.Id, NoteCodes.PairNotSustaining, "O par não sustenta presença no destino (está em aberto ou foi recusado): o resultado fica dito no par, mas não valida a capacidade."));
        }
        return (cut ? CapabilityChecks.Partial : CapabilityChecks.Checked, notes);
    }

    private static JsonObject Capability(ParityCapabilityRef capability) => new()
    {
        ["id"] = capability.Id, ["kind"] = capability.Kind, ["method"] = capability.Method, ["path"] = capability.Path, ["route"] = capability.Route
    };

    private static string Address(ParityCapabilityRef capability) =>
        capability.Route ?? (capability.Path is null ? capability.Kind : $"{capability.Method} {capability.Path}".Trim());

    private static string Guide(string path, string pairId) => $$"""
        ## Como escrever os cenários

        Grave um arquivo JSON em {{path}} e chame {{CheckTool}}. O arquivo segue o contrato "{{ParityScenarioContract.Version}}". Cada cenário é de um par de capacidades (legacy e modern são os ids da lista acima) e descreve, de fora, o que a capacidade faz: os mesmos passos rodam no legado e no moderno. Campo desconhecido recusa o arquivo inteiro.

        ```json
        {
          "contract": "{{ParityScenarioContract.Version}}",
          "pairId": "{{pairId}}",
          "scenarios": [
            {
              "id": "abrir-pedidos",
              "title": "A lista de pedidos abre e mostra o título",
              "legacy": "<id da capacidade do legado>",
              "modern": "<id da capacidade do moderno>",
              "routes": { "legacy": "/painel/pedidos", "modern": "/pedidos" },
              "steps": [
                { "kind": "open", "path": "{{ParityScenarioContract.RouteMarker}}" },
                { "kind": "wait_visible", "target": { "by": "role", "role": "heading", "value": "Pedidos" } }
              ],
              "writes": []
            }
          ]
        }
        ```

        ## Regras

        - Os passos são os do plano de testes da avaliação do sistema, com o mesmo vocabulário fechado ({{string.Join(", ", StepKinds.All)}}); os campos e limites de cada passo estão em spock_assessment_plan_prepare.
        - A única diferença permitida entre os lados é o endereço de entrada: declare routes com o caminho no legado e no moderno e use {{ParityScenarioContract.RouteMarker}} como o campo path inteiro do passo. Sem routes, o cenário roda o mesmo caminho nos dois lados.
        - Caixa-preta: afirme o que a pessoa vê e o que a aplicação responde (texto, rótulo, papel acessível, status e forma da resposta). Nada de detalhe de implementação de um lado, como seletor ou identificador de teste que só um deles tem.
        - Prefira cenários que só leem. Escrita (POST, PUT, PATCH, DELETE) só vale declarada em writes, com método e caminho exatos, e a pessoa confirma o cenário antes de rodar.
        - Nunca escreva usuário nem senha: no passo fill, use "secret": "username" ou "password". A pessoa informa a credencial de cada aplicação no Spock.
        - Ids de cenário usam letras minúsculas, números e hífen; até {{PlanValidator.MaxScenarios}} cenários por arquivo. Mais de um cenário pode falar do mesmo par.

        ## O que conta

        - Verde no legado e no moderno: o cenário concorda, e é isso que valida o que ele exercita. Não valida a capacidade inteira.
        - Verde num lado e vermelho no outro: evidência contrária, e a capacidade sai como comportamento diferente.
        - Qualquer outro desfecho (não rodou até o fim num lado, ou vermelho nos dois) é "Sem dado": não conta a favor nem contra. Vermelho nos dois lados quer dizer que o cenário não descreve o legado: corrija o cenário.
        - Você não executa nada e não declara resultado. A pessoa escolhe a avaliação do sistema de cada aplicação e manda executar no Spock; o resultado gravado vem da execução.
        """;

    private sealed record Target(AuthorizedProject Project, ModernizationPair Pair, ModernizationParityReader Reader, IProjectFiles Files, string Path, Func<string, bool> InBinding);

    private Target Open(McpCall call)
    {
        var authorizer = workspaces();
        var resolver = new McpProjectResolver(authorizer, workingDirectory, scope);
        var asked = resolver.Resolve(McpArguments.Text(call.Arguments, "project", MaxArgument));
        var inScope = resolver.Projects();
        bool InBinding(string projectId) => inScope.Any(project => project.ProjectId == projectId);
        var reader = reading(authorizer);
        var pair = Choose(asked, reader.PairsOf(asked.ProjectId, InBinding), McpArguments.Text(call.Arguments, "pair", MaxArgument));
        var project = inScope.First(item => item.ProjectId == pair.ModernProjectId);
        if (!authorizer.TryGetRoot(project.ProjectId, out var root)) throw new McpToolException("O projeto não está autorizado no Spock.", McpErrorCodes.ProjectNotAuthorized);
        call.ProjectId = project.ProjectId;
        var projectFiles = files.Open(root);
        // Caminho completo: a sessão do agente pode estar aberta em outra pasta, e um caminho relativo iria parar lá.
        var path = Path.Combine(root, ParityScenarioProposals.PathIn(projectFiles).Replace('/', Path.DirectorySeparatorChar));
        return new Target(project, pair, reader, projectFiles, path, InBinding);
    }

    // O par pedido em 'pair', ou o único em que o projeto é o moderno. Só entram os pares que a conexão lê: os dois projetos no escopo dela.
    private static ModernizationPair Choose(AuthorizedProject asked, IReadOnlyList<ModernizationPair> readable, string? wanted)
    {
        if (wanted is not null) return readable.FirstOrDefault(pair => pair.Id == wanted) ?? throw Unavailable();
        var mine = readable.Where(pair => pair.ModernProjectId == asked.ProjectId).ToList();
        return mine.Count switch
        {
            1 => mine[0],
            0 => throw new McpToolException($"{asked.DisplayName} não é o projeto moderno de nenhum par de modernização disponível para esta conexão. A pessoa cria o par no Spock, e os dois projetos precisam estar no escopo da conexão.", McpErrorCodes.ItemNotFound),
            _ => throw new McpToolException($"{asked.DisplayName} é o projeto moderno de mais de um par. Informe 'pair' com um destes ids: {string.Join(", ", mine.Select(pair => pair.Id))}.")
        };
    }

    private static async Task<ParityStateReport> ReportAsync(Target target, CancellationToken ct)
    {
        try
        {
            return (await target.Reader.ReadAsync(target.Pair.Id, target.InBinding, ct, ParityMatchWire.MaxLimit)).Parity;
        }
        // O par pode ser removido, ou um projeto dele sair das pastas autorizadas, entre a escolha e a leitura.
        catch (EngineException ex) when (ex.Code is ModernizationPairService.NotFound or ModernizationPairService.ProjectNotAuthorized)
        {
            throw Unavailable();
        }
    }

    private static McpToolException Unavailable() => new(
        "O par de modernização não existe ou não está disponível para esta conexão: os dois projetos do par precisam estar no escopo dela.", McpErrorCodes.ItemNotFound);

    private void Audit(string projectId, string tool, string? client, int items)
    {
        if (audit is null) return;
        var detail = new JsonObject { ["projectId"] = projectId, ["tool"] = tool, ["items"] = items, ["paths"] = new JsonArray(), ["files"] = 0 };
        if (client is not null) detail["client"] = client;
        audit.Record(ProjectContextTools.ReadAction, detail);
    }

    private static JsonObject Header(JsonObject own)
    {
        var properties = new JsonObject
        {
            ["projectId"] = Text("Id da cópia de trabalho (p-) do projeto moderno do par."),
            ["name"] = Text("Nome de exibição do projeto moderno."),
            ["pairId"] = Text("Id do par de modernização (pair-).")
        };
        foreach (var (key, value) in own) properties[key] = value?.DeepClone();
        return properties;
    }

    private static JsonObject CapabilitySchema(string description) => Object(description, new JsonObject
    {
        ["id"] = Text("O id da capacidade: é o que vai em legacy ou modern no cenário."),
        ["kind"] = Text("O tipo da capacidade."),
        ["method"] = NullableText("O verbo, só em endpoint."),
        ["path"] = NullableText("O caminho, quando a capacidade tem."),
        ["route"] = NullableText("A rota da tela, quando a capacidade é uma tela.")
    });

    private static JsonObject PrepareSchema() => Root(Header(new JsonObject
    {
        ["legacyProjectId"] = Text("Id da cópia de trabalho (p-) do projeto legado do par."),
        ["scenariosPath"] = Text("Caminho completo do arquivo onde gravar os cenários, no projeto moderno."),
        ["contract"] = Text("O contrato do arquivo de cenários."),
        ["routeMarker"] = Text("O marcador que, como path inteiro de um passo, recebe o endereço de entrada de cada lado."),
        ["stepKinds"] = Strings("Os passos que um cenário aceita: os mesmos do plano de testes da avaliação do sistema."),
        ["locatorKinds"] = Strings("Como um passo localiza um elemento: role, label ou testid."),
        ["parityReady"] = Flag("A paridade do par está calculada para a revisão atual dos dois índices. Falso: capabilities vem vazia."),
        ["capabilities"] = List(Object("Um par de capacidades que a paridade sustenta.", new JsonObject
        {
            [ParityRoles.Legacy] = CapabilitySchema("A capacidade do legado."),
            [ParityRoles.Modern] = CapabilitySchema("A capacidade do moderno."),
            ["passed"] = Count("Cenários deste par verdes nos dois lados na observação que vale."),
            ["failed"] = Count("Cenários deste par verdes num lado e vermelhos no outro na observação que vale.")
        }), "Os pares que sustentam presença no destino, primeiro os sem cenário observado; até 50."),
        ["omitted"] = Count("Pares que não couberam em capabilities."),
        ["existing"] = Object("O arquivo de cenários que já está gravado; nulo quando não há.", new JsonObject
        {
            ["valid"] = Flag("Passa na conferência."), ["scenarios"] = Count("Cenários do arquivo; zero quando ele não é aceito."),
            ["problems"] = Count("Problemas que a conferência achou.")
        }, nullable: true),
        ["guide"] = Text("As regras, o formato e um exemplo dos cenários, em texto.")
    }));

    private static JsonObject CheckSchema() => Root(Header(new JsonObject
    {
        ["found"] = Flag("Há um arquivo de cenários gravado."),
        ["path"] = Text("Caminho completo do arquivo de cenários."),
        ["valid"] = Flag("Os cenários passam na conferência dos dois lados; falso quando o arquivo não existe."),
        ["hash"] = NullableText("O hash dos cenários conferidos: é o que a pessoa aprova ao mandar executar. Nulo quando o arquivo não é aceito."),
        ["scenarios"] = NullableCount("Cenários do arquivo; nulo quando ele não é aceito ou não existe."),
        ["steps"] = NullableCount("Passos de todos os cenários; nulo quando o arquivo não é aceito ou não existe."),
        ["writes"] = NullableCount("Escritas declaradas em todos os cenários; nulo quando o arquivo não é aceito ou não existe."),
        ["capabilities"] = Enum(
            "Se os pares de capacidades foram conferidos contra a leitura da paridade: checked, partial (a leitura veio cortada) ou not_checked (arquivo não aceito ou paridade não calculada).",
            CapabilityChecks.Checked, CapabilityChecks.Partial, CapabilityChecks.NotChecked),
        ["notes"] = List(Object("Um aviso sobre o par de capacidades de um cenário. Não recusa o arquivo.", new JsonObject
        {
            ["scenario"] = Text("O id do cenário."),
            ["code"] = Enum("O aviso.", NoteCodes.LegacyUnknown, NoteCodes.PairNotProposed, NoteCodes.PairNotSustaining),
            ["message"] = Text("O que a leitura da paridade diz do par e o que isso muda no resultado.")
        }), "Cenários cujo resultado não vai validar a capacidade; vazio quando todos falam de um par que sustenta."),
        ["problems"] = List(Object("Um problema do arquivo.", new JsonObject
        {
            ["code"] = Text("Código do problema."), ["where"] = Text("O caminho do campo, como scenarios[0].steps[1]."), ["message"] = Text("O que está errado e como corrigir.")
        }), "Tudo o que a conferência achou, até 50; vazio quando o arquivo passa.")
    }));
}
