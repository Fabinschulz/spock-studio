using Mariliz.Application.Engineering;
using Mariliz.Application.Harness;
using Mariliz.Application.Quality.Conformance;
using Mariliz.Application.Quality.Rules;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Core.Policy;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

public class HarnessRubricTests
{
    private const string GeneralPath = ".claude/rules/spock-general.md";
    private const string DotnetPath = ".claude/rules/spock-stack-dotnet.md";
    private const string SkillPath = ".claude/skills/spock-stack-dotnet/SKILL.md";
    private const string DotnetRule = "---\npaths:\n  - \"**/*.cs\"\n  - \"api/**/*.csproj\"\n---\n\n# .NET rules\n\n- Use `async`/`await` end to end.\n";

    private static HarnessFileStatus File(string path, string state = "intact", string mode = "file") => new(path, mode, state);

    private static HarnessComponentStatus Component(string id, string kind, params HarnessFileStatus[] files) =>
        new(id, $"rotulo {id}", kind, "0.1.0", "intact", true, files);

    private static HarnessStatus Status(params HarnessComponentStatus[] components) =>
        new("p", DateTimeOffset.UnixEpoch, true, true, "1", "claude-code", null, components, [], components.Length, 0, 0, 0);

    private static MemoryProjectFiles Project()
    {
        var files = new MemoryProjectFiles();
        files.Write(GeneralPath, "# General\n\n- Keep one reason to change per module.\n");
        files.Write(DotnetPath, DotnetRule);
        files.Write(SkillPath, "---\nname: spock-stack-dotnet\ndescription: x\n---\n\n# .NET checklist\n\n- Check the cancellation token.\n");
        return files;
    }

    private static HarnessStatus Applied() => Status(
        Component(Catalog.RuleGeneral, "rule", File(GeneralPath)),
        Component(Catalog.RuleStackDotnet, "rule", File(DotnetPath)),
        Component(Catalog.SkillStackDotnet, "skill", File(SkillPath)));

    private static ProjectRuleDeclarations Declared(string yaml) => ProjectRuleReader.Parse(yaml);

    [Fact]
    public void Regras_e_skills_intactas_entram_com_o_texto_que_o_harness_gravou()
    {
        var rubric = HarnessRubricExtractor.Extract(Applied(), Project(), ProjectRuleDeclarations.None);

        Assert.Equal([Catalog.RuleGeneral, Catalog.RuleStackDotnet, Catalog.SkillStackDotnet], rubric.Entries.Select(entry => entry.Id));
        Assert.Equal([RubricSources.HarnessRule, RubricSources.HarnessRule, RubricSources.HarnessSkill], rubric.Entries.Select(entry => entry.Source));
        Assert.Contains("one reason to change", rubric.Entries[0].Text);
        Assert.Empty(rubric.Omissions);
    }

    [Fact]
    public void O_cabecalho_paths_diz_onde_a_regra_vale_e_sai_do_texto()
    {
        var rubric = HarnessRubricExtractor.Extract(Applied(), Project(), ProjectRuleDeclarations.None);

        var dotnet = rubric.Entries.Single(entry => entry.Id == Catalog.RuleStackDotnet);
        Assert.Equal(["**/*.cs", "api/**/*.csproj"], dotnet.AppliesTo);
        Assert.StartsWith("# .NET rules", dotnet.Text);
        Assert.Empty(rubric.Entries.Single(entry => entry.Id == Catalog.RuleGeneral).AppliesTo);
    }

    [Theory]
    [InlineData("modified", RubricOmissionReasons.Modified)]
    [InlineData("kept", RubricOmissionReasons.Kept)]
    [InlineData("missing", RubricOmissionReasons.Missing)]
    [InlineData("outOfScope", RubricOmissionReasons.OutOfScope)]
    public void Arquivo_que_a_pessoa_mexeu_fica_fora_da_rubrica_e_volta_como_omissao(string state, string reason)
    {
        var status = Status(
            Component(Catalog.RuleGeneral, "rule", File(GeneralPath, state)),
            Component(Catalog.RuleStackDotnet, "rule", File(DotnetPath)));

        var rubric = HarnessRubricExtractor.Extract(status, Project(), ProjectRuleDeclarations.None);

        Assert.Equal([Catalog.RuleStackDotnet], rubric.Entries.Select(entry => entry.Id));
        var omission = Assert.Single(rubric.Omissions);
        Assert.Equal((Catalog.RuleGeneral, GeneralPath, reason), (omission.Id, omission.Path, omission.Reason));
    }

    [Fact]
    public void Agente_hook_e_configuracao_nao_entram_nem_o_que_nao_aparece_num_diff()
    {
        var files = Project();
        files.Write(".claude/agents/spock-code-reviewer.md", "# Reviewer\n");
        files.Write(".claude/rules/spock-repo.md", "# Commands\n");
        files.Write("CLAUDE.md", "bloco do spock");
        files.Write(".claude/skills/spock-harness-contract/SKILL.md", "# Contract\n");
        files.Write(".claude/rules/spock-patterns-react.md", "# Patterns\n");
        var status = Status(
            Component(Catalog.RuleGeneral, "rule", File(GeneralPath)),
            Component(Catalog.AgentCodeReviewer, "agent", File(".claude/agents/spock-code-reviewer.md")),
            Component(Catalog.HookPolicy, "hook", File(".claude/hooks/p.py")),
            Component(Catalog.ConfigDeclaration, "config", File("spock.yaml")),
            Component(Catalog.RuleRepoCommands, "rule", File(".claude/rules/spock-repo.md")),
            Component(Catalog.IdeClaudeBootstrap, "rule", File("CLAUDE.md", mode: "block")),
            Component(Catalog.SkillHarnessContract, "skill", File(".claude/skills/spock-harness-contract/SKILL.md")),
            Component(Catalog.RulePatternsReact, "rule", File(".claude/rules/spock-patterns-react.md")));

        var rubric = HarnessRubricExtractor.Extract(status, files, ProjectRuleDeclarations.None);

        Assert.Equal([Catalog.RuleGeneral], rubric.Entries.Select(entry => entry.Id));
        Assert.Empty(rubric.Omissions);
    }

    [Fact]
    public void Regra_gerada_que_nao_e_do_catalogo_entra_pelo_lock_como_a_proposta_aprovada()
    {
        var files = Project();
        var path = ".claude/rules/spock-custom-naming.md";
        files.Write(path, "# Naming\n\nWhy: x\n\n- Name handlers after the use case.\n");
        var status = Status(Component(Catalog.CustomRulePrefix + "naming", "rule", File(path)));

        var rubric = HarnessRubricExtractor.Extract(status, files, ProjectRuleDeclarations.None);

        Assert.Equal(Catalog.CustomRulePrefix + "naming", Assert.Single(rubric.Entries).Id);
    }

    [Fact]
    public void Arquivo_listado_mas_vazio_ou_ilegivel_vira_omissao()
    {
        var files = Project();
        files.Write(GeneralPath, "  \n");
        files.Remove(DotnetPath);
        var status = Status(
            Component(Catalog.RuleGeneral, "rule", File(GeneralPath)),
            Component(Catalog.RuleStackDotnet, "rule", File(DotnetPath)));

        var rubric = HarnessRubricExtractor.Extract(status, files, ProjectRuleDeclarations.None);

        Assert.True(rubric.IsEmpty);
        Assert.All(rubric.Omissions, omission => Assert.Equal(RubricOmissionReasons.Unreadable, omission.Reason));
        Assert.Equal(2, rubric.Omissions.Count);
    }

    [Fact]
    public void Regras_QR_declaradas_entram_com_a_gravidade_e_o_modo_que_valem_para_o_projeto()
    {
        var declared = Declared("rules:\n  - id: QR-REL-002\n    severity: high\n    mode: blocking\n  - id: QR-REL-001\n");

        var rubric = HarnessRubricExtractor.Extract(null, Project(), declared);

        Assert.Equal(["QR-REL-001", "QR-REL-002"], rubric.Entries.Select(entry => entry.Id).Order());
        var asyncVoid = rubric.Entries.Single(entry => entry.Id == "QR-REL-002");
        Assert.Equal((RubricSources.ProjectRule, "high", "blocking"), (asyncVoid.Source, asyncVoid.Severity, asyncVoid.Mode));
        Assert.Contains("devolvem Task", asyncVoid.Text);
        Assert.Null(asyncVoid.Path);
    }

    [Fact]
    public void Regra_QR_sem_ajuste_algum_tambem_entra_porque_declara_que_o_projeto_se_importa()
    {
        var rubric = HarnessRubricExtractor.Extract(null, Project(), Declared("rules:\n  - id: QR-SEC-005\n    severity: medium\n"));

        var entry = Assert.Single(rubric.Entries);
        Assert.Equal("QR-SEC-005", entry.Id);
    }

    [Fact]
    public void Regra_QR_desconhecida_duplicada_ou_decidida_por_outro_juiz_nao_entra()
    {
        var declared = Declared("rules:\n  - id: QR-XXX-999\n  - id: QR-REL-002\n  - id: QR-REL-002\n  - id: QR-MOD-001\n  - id: QR-REQ-001\n  - id: QR-GATE-001\n  - id: QR-DEP-001\n  - id: QR-ARC-001\n");

        var rubric = HarnessRubricExtractor.Extract(null, Project(), declared);

        Assert.Equal(["QR-REL-002"], rubric.Entries.Select(entry => entry.Id));
    }

    [Fact]
    public void Sem_harness_e_sem_declaracao_a_rubrica_e_vazia()
    {
        var rubric = HarnessRubricExtractor.Extract(null, Project(), ProjectRuleDeclarations.None);

        Assert.True(rubric.IsEmpty);
        Assert.Empty(rubric.Omissions);
        Assert.Equal(0, rubric.Chars);
    }

    [Fact]
    public void Harness_nao_aplicado_nao_traz_regra_nenhuma()
    {
        var status = new HarnessStatus("p", DateTimeOffset.UnixEpoch, false, true, null, null, null, [], [], 0, 0, 0, 0);

        Assert.True(HarnessRubricExtractor.Extract(status, Project(), ProjectRuleDeclarations.None).IsEmpty);
    }

    [Fact]
    public void Regra_maior_que_o_teto_e_cortada_numa_quebra_de_linha_e_marcada()
    {
        var files = Project();
        files.Write(GeneralPath, string.Join('\n', Enumerable.Range(0, 2000).Select(i => $"- regra numero {i} que ocupa espaco")));

        var rubric = HarnessRubricExtractor.Extract(Status(Component(Catalog.RuleGeneral, "rule", File(GeneralPath))), files, ProjectRuleDeclarations.None);

        var entry = Assert.Single(rubric.Entries);
        Assert.True(entry.Truncated);
        Assert.True(entry.Text.Length <= HarnessRubricExtractor.MaxEntryChars + 40);
        Assert.EndsWith("(regra cortada por tamanho)", entry.Text);
        Assert.DoesNotContain("regra numero 1999", entry.Text);
    }

    [Fact]
    public void Passando_do_orcamento_total_a_regra_que_nao_cabe_fica_fora_e_as_declaradas_continuam()
    {
        var files = new MemoryProjectFiles();
        var components = new List<HarnessComponentStatus>();
        foreach (var id in new[] { "a", "b", "c", "d", "e" })
        {
            var path = $".claude/rules/spock-custom-{id}.md";
            files.Write(path, new string(id[0], HarnessRubricExtractor.MaxEntryChars - 100));
            components.Add(Component($"{Catalog.CustomRulePrefix}{id}", "rule", File(path)));
        }

        var rubric = HarnessRubricExtractor.Extract(Status([.. components]), files, Declared("rules:\n  - id: QR-REL-002\n"));

        Assert.Contains(rubric.Entries, entry => entry.Id == "QR-REL-002");
        Assert.True(rubric.Chars <= HarnessRubricExtractor.MaxRubricChars);
        var omitted = Assert.Single(rubric.Omissions);
        Assert.Equal(RubricOmissionReasons.TooLarge, omitted.Reason);
        Assert.Equal($"{Catalog.CustomRulePrefix}e", omitted.Id);
    }

    [Fact]
    public void A_mesma_entrada_da_sempre_a_mesma_rubrica_na_mesma_ordem()
    {
        var reversed = Status([.. Applied().Components.Reverse()]);
        var declared = Declared("rules:\n  - id: QR-REL-002\n  - id: QR-REL-001\n");

        var first = HarnessRubricExtractor.Extract(Applied(), Project(), declared);
        var second = HarnessRubricExtractor.Extract(reversed, Project(), declared);

        Assert.Equal(first.Entries.Select(entry => (entry.Id, entry.Text)), second.Entries.Select(entry => (entry.Id, entry.Text)));
    }

    [Fact]
    public async Task Com_o_harness_de_verdade_a_rubrica_traz_as_regras_do_stack_e_perde_a_que_a_pessoa_editou()
    {
        using var project = TempProject.Dotnet();
        SpecificationFixture.Install(project);
        var journey = new Journey(project);
        await journey.ApplyAsync(await journey.PlanAsync());

        var workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem());
        var projectId = workspace.Authorize(project.Root).Project!.ProjectId;
        var factory = new TestFilesFactory();
        var service = new HarnessStatusService(workspace, factory, new FakeClock());
        var files = factory.Open(project.Root);

        var fresh = HarnessRubricExtractor.Extract(service.Inspect(projectId), files, ProjectRuleDeclarations.None);

        var ids = fresh.Entries.Select(entry => entry.Id).ToList();
        Assert.Contains(Catalog.RuleGeneral, ids);
        Assert.Contains(Catalog.RuleStackDotnet, ids);
        Assert.DoesNotContain(Catalog.RuleRepoCommands, ids);
        Assert.DoesNotContain(Catalog.SkillHarnessContract, ids);
        Assert.DoesNotContain(Catalog.AgentCodeReviewer, ids);
        Assert.Empty(fresh.Omissions);
        var dotnet = fresh.Entries.Single(entry => entry.Id == Catalog.RuleStackDotnet);
        Assert.NotEmpty(dotnet.AppliesTo);
        Assert.DoesNotContain("{{", dotnet.Text);

        project.Write(HarnessNaming.Spock.RuleGeneral, project.Read(HarnessNaming.Spock.RuleGeneral) + "\n- regra minha\n");
        var edited = HarnessRubricExtractor.Extract(service.Inspect(projectId), files, ProjectRuleDeclarations.None);

        Assert.DoesNotContain(edited.Entries, entry => entry.Id == Catalog.RuleGeneral);
        var omission = Assert.Single(edited.Omissions);
        Assert.Equal((Catalog.RuleGeneral, RubricOmissionReasons.Modified), (omission.Id, omission.Reason));
    }
}
