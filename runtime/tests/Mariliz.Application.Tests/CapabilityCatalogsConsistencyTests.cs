using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.AiTools;
using Mariliz.Application.Boot;
using Mariliz.Application.Context;
using Mariliz.Application.Discovery;
using Mariliz.Application.Harness;
using Mariliz.Application.Mcp;
using Mariliz.Core.Plan;

namespace Mariliz.Application.Tests;

// INT-14 (L12): o Spock tem quatro catálogos de "capacidade" (fichas do Boot, ferramentas MCP, componentes do Harness, CLIs de agentes)
// e dois reconhecedores de intenção (o léxico do Boot e o da interface). Eles não derivam de uma fonte só (docs/integration-audit/
// INT-14-catalogos-de-capacidade.md explica o porquê); este arquivo prova o que hoje é igual e lista as divergências, para que uma
// nova divergência reprove em vez de aparecer em produção.
public sealed partial class CapabilityCatalogsConsistencyTests
{
    private static readonly string[] AskKinds = ["request", "agent", "assistant", "idea"];

    // O Gemini é um agente que o Spock chama pela CLI (AiToolCatalog), mas não tem ambiente de IDE nem projeção do Harness
    // (AiEnvironments): a divergência é de propósito e fica escrita aqui.
    private static readonly string[] AgentCliWithoutEnvironment = [AiToolCatalog.Gemini];

    private static readonly string[] KnownGuideIntentsTheToolRejects = [ContextIntents.Architecture];

    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine([ContractFiles.Root, .. parts]));

    private static string StaticText(string field) =>
        (string)typeof(HarnessComposition).GetField(field, BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;

    [GeneratedRegex(@"\b(?:spock_[a-z][a-z_]*|(?:iac|cloud|aws|azure|gcp)_[a-z][a-z_]*)\b")]
    private static partial Regex ToolMention();

    // ---- Boot x MCP x Harness: o que cada texto cita tem de existir ----

    [Fact]
    public void Toda_ferramenta_MCP_citada_por_ficha_do_Boot_guia_ativo_ou_bloco_existe_no_catalogo_MCP()
    {
        var known = McpCatalog.Fixed.Select(info => info.Name).ToHashSet(StringComparer.Ordinal);
        var assets = Directory.EnumerateFiles(Path.Combine(ContractFiles.Root, "runtime", "Mariliz.Application", "Assets"), "*", SearchOption.AllDirectories)
            .Where(file => file.EndsWith(".md") || file.EndsWith(".json") || file.EndsWith(".sh") || file.EndsWith(".mdc"))
            .Select(file => (Source: "Assets/" + Path.GetRelativePath(Path.Combine(ContractFiles.Root, "runtime", "Mariliz.Application", "Assets"), file), Text: File.ReadAllText(file)));

        var sources = CapabilityCatalog.All.Select(capability => (Source: "ficha " + capability.Id,
                Text: string.Join('\n', [capability.Description, capability.ExpectedResult, .. capability.Goals, .. capability.Validations, .. capability.Preconditions])))
            .Concat(McpToolGuide.Entries.Select(entry => (Source: "guia " + entry.Name, Text: entry.When)))
            .Concat([(Source: "bloco do CLAUDE.md", Text: StaticText("ClaudeBlock")), (Source: "regra do Cursor", Text: StaticText("CursorRule"))])
            .Concat(assets);

        var unknown = sources
            .SelectMany(source => ToolMention().Matches(source.Text).Select(match => (source.Source, Name: match.Value)))
            .Where(pair => !known.Contains(pair.Name))
            .Select(pair => $"{pair.Source} cita {pair.Name}")
            .Distinct().ToList();

        Assert.True(unknown.Count == 0, "Ferramentas citadas que o catálogo MCP não tem: " + string.Join("; ", unknown));
    }

    [Fact]
    public void As_fichas_do_Boot_so_citam_agentes_e_skills_que_o_catalogo_do_Harness_tem()
    {
        var problems = new List<string>();
        foreach (var capability in CapabilityCatalog.All)
        {
            foreach (var agent in capability.Agents)
                if (Catalog.Find($"mariliz.agent.{agent}")?.Kind != ComponentKind.Agent) problems.Add($"{capability.Id}: agente {agent}");
            foreach (var skill in capability.Skills)
                if (Catalog.Find($"mariliz.skill.{skill}")?.Kind != ComponentKind.Skill) problems.Add($"{capability.Id}: skill {skill}");
        }

        Assert.True(problems.Count == 0, "Citados e ausentes no Harness: " + string.Join("; ", problems));
        // Prova de que o teste olha para algo: hoje há citações.
        Assert.Contains(CapabilityCatalog.All, capability => capability.Agents.Count > 0);
    }

    [Fact]
    public void Os_agentes_citados_nas_fichas_tem_arquivo_de_definicao_no_Harness()
    {
        var assets = Path.Combine(ContractFiles.Root, "runtime", "Mariliz.Application", "Assets", "agents");
        var missing = CapabilityCatalog.All.SelectMany(capability => capability.Agents).Distinct()
            .Where(agent => !File.Exists(Path.Combine(assets, agent + ".md"))).ToList();

        Assert.Empty(missing);
    }

    [Fact]
    public void O_guia_do_bootstrap_cita_toda_intencao_de_contexto_que_o_MCP_oferece()
    {
        var entry = McpToolGuide.Entries.Single(item => item.Name == "spock_context_bootstrap").When;
        var offered = ContextIntents.ForMcp.Where(intent => intent != ContextIntents.Bootstrap).ToList();
        var cited = ContextIntents.Available.Where(intent => entry.Contains($"`{intent}`")).ToList();

        Assert.All(offered, intent => Assert.Contains($"`{intent}`", entry));
        // Divergência conhecida: o guia cita `architecture`, que é intenção do motor mas que a ferramenta recusa (ContextIntents.ForMcp). Corrigir o texto
        // muda o bloco que o Harness grava nos projetos, então fica para uma entrega com a versão do componente; este teste impede que apareça outra.
        Assert.Equal(KnownGuideIntentsTheToolRejects, cited.Except(ContextIntents.ForMcp));
    }

    // ---- Boot x CLIs de agentes ----

    [Fact]
    public void Toda_CLI_de_agente_tem_ambiente_de_IDE_ou_a_divergencia_esta_declarada_e_a_ficha_do_Boot_cita_todas()
    {
        var environments = AiEnvironments.Known.ToHashSet(StringComparer.Ordinal);
        var withoutEnvironment = AiToolCatalog.All.Where(tool => !environments.Contains(tool.Id)).Select(tool => tool.Id).ToList();

        Assert.Equal(AgentCliWithoutEnvironment.Order(StringComparer.Ordinal), withoutEnvironment.Order(StringComparer.Ordinal));
        Assert.All(AiEnvironments.Known, environment => Assert.Contains(AiToolCatalog.All, tool => tool.Id == environment));

        var detect = CapabilityCatalog.Find("ai.agents_detect")!.Description;
        Assert.All(AiToolCatalog.All, tool => Assert.Contains(tool.Name.Split(' ')[0], detect));
    }

    // ---- Os dois reconhecedores de intenção ----

    [Fact]
    public void As_dicas_do_Boot_sao_as_mesmas_em_C_na_interface_e_cada_uma_aponta_para_uma_unica_ficha()
    {
        var bootHints = (string[])typeof(BootService).GetField("Hints", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        var catalogHints = CapabilityCatalog.All.SelectMany(capability => capability.Hints).Distinct().ToList();

        Assert.Equal(AskKinds.Order(StringComparer.Ordinal), bootHints.Order(StringComparer.Ordinal));
        Assert.Equal(AskKinds.Order(StringComparer.Ordinal), catalogHints.Order(StringComparer.Ordinal));
        Assert.All(AskKinds, kind => Assert.Single(CapabilityCatalog.All, capability => capability.Hints.Contains(kind)));

        Assert.Equal(AskKinds.Order(StringComparer.Ordinal), UnionMembers(Read("desktop", "ui", "src", "features", "boot", "service", "boot-api.ts"), "BootHint").Order(StringComparer.Ordinal));
        Assert.Equal(AskKinds.Order(StringComparer.Ordinal), UnionMembers(Read("desktop", "ui", "src", "features", "ask", "domain", "intent.ts"), "AskKind").Order(StringComparer.Ordinal));
    }

    [Fact]
    public void O_que_a_interface_mapeia_para_cada_tipo_de_pedido_e_a_ficha_do_Boot_que_leva_aquela_dica()
    {
        var home = Read("desktop", "ui", "src", "features", "home", "home-page.tsx");
        var block = Regex.Match(home, @"CAPABILITY_BY_KIND: Record<AskKind, string> = \{(?<body>.*?)\};", RegexOptions.Singleline).Groups["body"].Value;
        var byKind = Regex.Matches(block, @"(?<kind>\w+): '(?<id>[a-z_.]+)'").ToDictionary(match => match.Groups["kind"].Value, match => match.Groups["id"].Value);

        var paths = Regex.Matches(Read("desktop", "ui", "src", "shared", "routing", "paths.ts"), @"(?<name>\w+): '(?<path>/[a-z/-]*)'")
            .ToDictionary(match => match.Groups["name"].Value, match => match.Groups["path"].Value);
        var intent = Read("desktop", "ui", "src", "features", "ask", "domain", "intent.ts");

        Assert.Equal(AskKinds.Order(StringComparer.Ordinal), byKind.Keys.Order(StringComparer.Ordinal));
        foreach (var kind in AskKinds)
        {
            var capability = CapabilityCatalog.All.Single(item => item.Hints.Contains(kind));
            Assert.Equal(capability.Id, byKind[kind]);

            var option = Regex.Match(intent, $@"^  {kind}: \{{.*?to: paths\.(?<path>\w+)", RegexOptions.Singleline | RegexOptions.Multiline).Groups["path"].Value;
            Assert.Equal(capability.Route, paths[option]);
        }
    }

    [Fact]
    public void Os_dois_reconhecedores_concordam_ou_divergem_com_motivo_escrito_na_fixture()
    {
        var recognizer = new IntentRecognizer(new CapabilityRegistry());
        var cases = ((JsonArray)ContractFilesFixture()["cases"]!).Cast<JsonObject>().ToList();
        var problems = new List<string>();

        foreach (var item in cases)
        {
            var text = (string)item["text"]!;
            var ask = (string)item["ask"]!;
            var declared = (string)item["boot"]!;
            var reason = (string?)item["reason"];

            var got = BootIntentEvalTests.Outcome(recognizer.Recognize(new IntentRequest(text, ask, null, true)));
            if (got != declared) problems.Add($"\"{text}\": a fixture diz que o Boot resolve {declared}, e ele resolveu {got}");

            var agrees = CapabilityCatalog.All.Single(capability => capability.Hints.Contains(ask)).Id == declared;
            if (agrees && reason is not null) problems.Add($"\"{text}\": concordam, mas há 'reason'");
            if (!agrees && string.IsNullOrWhiteSpace(reason)) problems.Add($"\"{text}\": divergem sem 'reason'");
        }

        Assert.True(problems.Count == 0, string.Join("\n", problems));
        Assert.Contains(cases, item => item["reason"] is null);
        Assert.Contains(cases, item => item["reason"] is not null);
        Assert.All(AskKinds, kind => Assert.Contains(cases, item => (string)item["ask"]! == kind));
    }

    private static JsonNode ContractFilesFixture() => ContractFiles.ReadFixture("boot", "ask-routing.json")!;

    private static IEnumerable<string> UnionMembers(string source, string typeName)
    {
        var line = Regex.Match(source, $@"export type {typeName} =(?<body>[^;]+);").Groups["body"].Value;
        return Regex.Matches(line, "'(?<value>[a-z]+)'").Select(match => match.Groups["value"].Value).ToList();
    }
}
