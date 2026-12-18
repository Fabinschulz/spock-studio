using Mariliz.Application.Harness;
using Mariliz.Application.Intelligence;
using Mariliz.Application.Protocol;
using Mariliz.Application.PullRequestOps;
using Mariliz.Application.Repositories;
using Mariliz.Core.Policy;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// A inteligência que nasce durante a tarefa (conhecimento, decisões, arquitetura, skills, regras e agentes) é lida do git da worktree e
// vira informação para o PR e para a tela; o Spock não commita nada por causa dela. Git de verdade; o comando "spock" é o único dublê.
public sealed class IntelligenceExecutionTests : IDisposable
{
    private const string Branch = "spock/app-1-tarefa";
    private readonly RepositoryRig _rig = new();

    public void Dispose() => _rig.Dispose();

    private static string Git(RepositoryRig rig, string directory, params string[] args) => rig.Lab.Run(directory, args);

    private Journey Harness() => new(_rig.Project, async (spec, ct) =>
        spec.Executable == "spock" ? new Mariliz.Application.Ports.ProcessResult(0, "0.1.0\n", "", false, false) : await Journey.FakeInstaller(_rig.Project)(spec, ct));

    private async Task<PreparedWorkspace> PrepareWithHarnessAsync(IReadOnlyList<DatabaseDeclaration>? databases = null)
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Project.Write("src/App.cs", "class App {}\n");
        Git(_rig, _rig.Project.Root, "add", "-A");
        Git(_rig, _rig.Project.Root, "commit", "-q", "-m", "app");
        Git(_rig, _rig.Project.Root, "push", "-q", "origin", "develop");
        // A declaração da equipe é quem lista os bancos; o plano só os aplica.
        if (databases is not null)
            _rig.Project.Write(HarnessNaming.Spock.Declaration,
                "schema: 1\nproject:\n  id: spk-01M7GTEK00ABCDEFGHJKMNPQRS\n  name: loja\nimplementationModel: mariliz\naiEnvironment: claude-code\n"
                + "databases:\n" + string.Concat(databases.Select(database => $"- id: {database.Id}\n  engine: {database.Engine}\n")));
        var journey = Harness();
        await journey.ApplyAsync(await journey.PlanAsync(databases: databases));
        _rig.Authorize();
        var outcome = await _rig.PrepareAsync(Branch);
        Assert.True(outcome.State == PreparationStates.Ready, $"{outcome.State}: {outcome.Code} {outcome.Message}");
        return outcome.Workspace!;
    }

    private static void Write(PreparedWorkspace workspace, string relative, string content)
    {
        var path = Path.Combine(workspace.WorkingDirectory, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private void CommitAll(PreparedWorkspace workspace, string message)
    {
        Git(_rig, workspace.WorkingDirectory, "add", "-A");
        Git(_rig, workspace.WorkingDirectory, "-c", "user.name=Pessoa", "-c", "user.email=pessoa@exemplo.test", "commit", "-q", "-m", message);
    }

    private async Task<ExecutionIntelligence> DetectAsync() =>
        (await _rig.Tasks.ExecutionIntelligenceAsync(_rig.ProjectId, Branch, CancellationToken.None))!;

    [Fact]
    public async Task O_que_o_spock_levou_no_preparo_nao_conta_como_criado_na_tarefa()
    {
        await PrepareWithHarnessAsync();

        var created = await DetectAsync();

        Assert.False(created.HasContent);
    }

    [Fact]
    public async Task Conhecimento_decisao_e_arquitetura_criados_na_tarefa_chegam_com_a_origem()
    {
        var workspace = await PrepareWithHarnessAsync();
        Write(workspace, ".spock/decisions/adr-1.md", "# Usar fila\n");
        Write(workspace, ".spock/arquitetura/visao.md", "# Visão\n");
        CommitAll(workspace, "docs: decisões e arquitetura");
        Write(workspace, ".spock/knowledge/pagamentos.md", "# Pagamentos\n");

        var created = await DetectAsync();

        var decision = Assert.Single(created.Items, item => item.Kind == ExecutionKinds.Decision);
        Assert.Equal((ExecutionChanges.Created, IntelligenceOrigins.Person, true, IntelligenceCategories.Knowledge), (decision.Change, decision.Origin, decision.Committed, decision.Category));
        var architecture = Assert.Single(created.Items, item => item.Kind == ExecutionKinds.Architecture);
        Assert.True(architecture.Committed);
        var knowledge = Assert.Single(created.Items, item => item.Kind == ExecutionKinds.Knowledge);
        Assert.Equal((IntelligenceOrigins.Agent, false), (knowledge.Origin, knowledge.Committed));
        Assert.Equal(new ExecutionCounts(3, 0, 0, 0, 2, 1), created.Counts);
    }

    [Fact]
    public async Task Um_commit_assinado_por_agente_aponta_o_agente_como_origem()
    {
        var workspace = await PrepareWithHarnessAsync();
        Write(workspace, ".claude/agents/revisor-de-sql.md", "---\nname: revisor-de-sql\n---\nRevise SQL.\n");
        Git(_rig, workspace.WorkingDirectory, "add", "-A");
        Git(_rig, workspace.WorkingDirectory, "-c", "user.name=Pessoa", "-c", "user.email=pessoa@exemplo.test", "commit", "-q", "-m",
            "feat: agente\n\nCo-Authored-By: Claude <noreply@anthropic.com>");

        var item = Assert.Single((await DetectAsync()).Items);

        Assert.Equal((ExecutionKinds.Agent, IntelligenceOrigins.Agent, true), (item.Kind, item.Origin, item.Committed));
    }

    [Fact]
    public async Task Skills_e_regras_criadas_alteradas_e_removidas_aparecem_e_o_codigo_do_produto_nao()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Project.Write(".spock/knowledge/antigo.md", "# Antigo\n");
        _rig.Project.Write(".spock/knowledge/vai-mudar.md", "# Versão 1\n");
        _rig.Project.Write("src/App.cs", "class App {}\n");
        Git(_rig, _rig.Project.Root, "add", "-A");
        Git(_rig, _rig.Project.Root, "commit", "-q", "-m", "base");
        Git(_rig, _rig.Project.Root, "push", "-q", "origin", "develop");
        _rig.Authorize();
        var outcome = await _rig.PrepareAsync(Branch);
        var workspace = outcome.Workspace!;

        Write(workspace, ".claude/skills/migracoes/SKILL.md", "---\nname: migracoes\n---\nMigre com cuidado.\n");
        Write(workspace, ".claude/rules/estilo.md", "Use nomes claros.\n");
        Write(workspace, ".spock/knowledge/vai-mudar.md", "# Versão 2\n");
        File.Delete(Path.Combine(workspace.WorkingDirectory, ".spock", "knowledge", "antigo.md"));
        Write(workspace, "src/Outro.cs", "class Outro {}\n");
        Write(workspace, ".spock/proposal.json", "{}");
        Write(workspace, ".spock/outro.json", "{}");
        Write(workspace, ".claude/settings.local.json", "{}");

        var created = await DetectAsync();

        Assert.Equal(
            [(".claude/rules/estilo.md", ExecutionChanges.Created), (".claude/skills/migracoes/SKILL.md", ExecutionChanges.Created),
             (".spock/knowledge/antigo.md", ExecutionChanges.Removed), (".spock/knowledge/vai-mudar.md", ExecutionChanges.Modified)],
            created.Items.Select(item => (item.Path, item.Change)).OrderBy(pair => pair.Path, StringComparer.Ordinal));
        Assert.Equal(new ExecutionCounts(2, 1, 1, 0, 0, 4), created.Counts);
    }

    [Fact]
    public async Task Uma_decisao_gravada_na_pasta_de_adrs_do_projeto_conta_como_decisao_criada_pelo_agente()
    {
        var workspace = await PrepareWithHarnessAsync();
        Write(workspace, "src/Desconto.cs", "class Desconto {}\n");
        Write(workspace, "docs/adr/0001-arredondamento.md", "# ADR 0001: arredondamento comercial\n");
        Write(workspace, "docs/adr/diagrama.png", "não é um registro de decisão\n");
        Git(_rig, workspace.WorkingDirectory, "add", "-A");
        Git(_rig, workspace.WorkingDirectory, "-c", "user.name=Pessoa", "-c", "user.email=pessoa@exemplo.test", "commit", "-q", "-m",
            "docs(adr): arredondamento\n\nCo-Authored-By: Claude <noreply@anthropic.com>");

        var created = await DetectAsync();

        var decision = Assert.Single(created.Items);
        Assert.Equal(("docs/adr/0001-arredondamento.md", ExecutionKinds.Decision, IntelligenceCategories.Knowledge, ExecutionChanges.Created, IntelligenceOrigins.Agent, true),
            (decision.Path, decision.Kind, decision.Category, decision.Change, decision.Origin, decision.Committed));
        Assert.Equal(new ExecutionCounts(1, 0, 0, 0, 1, 0), created.Counts);
        Assert.Contains("docs/adr/0001-arredondamento.md", IntelligenceNarrative.PullRequestSection(null, created));
    }

    [Theory]
    [InlineData("docs/adr/0001-x.md", true)]
    [InlineData("docs/ADR/0001-x.md", true)]
    [InlineData("docs/architecture/decisions/0002-y.md", true)]
    [InlineData("adr/0003-z.md", true)]
    [InlineData("docs/adr/diagrama.png", false)]
    [InlineData("docs/adr-notas.md", false)]
    [InlineData("src/adr/0001-x.md", false)]
    [InlineData("README.md", false)]
    public void Registro_de_decisao_e_so_markdown_numa_pasta_de_adrs_da_raiz(string path, bool record) =>
        Assert.Equal(record, DecisionRecords.IsRecord(path));

    [Fact]
    public void A_orientacao_ao_agente_cita_so_lugares_que_a_deteccao_enxerga()
    {
        foreach (var folder in new[] { "docs/adr", "adr", "docs/decisions" })
        {
            Assert.Contains($"`{folder}`", DecisionRecords.Guidance);
            Assert.Equal(ExecutionKinds.Decision, IntelligencePolicy.ExecutionKind($"{folder}/0001-x.md"));
        }
        var spockFolder = $"{HarnessNaming.Spock.DecisionsFolder}/AAAA-MM-DD-assunto.md";
        Assert.Contains($"`{spockFolder}`", DecisionRecords.Guidance);
        Assert.Equal(ExecutionKinds.Decision, IntelligencePolicy.ExecutionKind(spockFolder.Replace("AAAA-MM-DD-assunto", "2026-12-18-x")));
    }

    [Fact]
    public async Task O_pedido_ao_agente_diz_onde_registrar_uma_decisao()
    {
        var workspace = await PrepareWithHarnessAsync();

        var brief = File.ReadAllText(workspace.BriefPath);

        Assert.Contains(DecisionRecords.Guidance, brief);
    }

    [Fact]
    public async Task Segredo_num_arquivo_criado_e_apontado_sem_levar_o_conteudo_para_o_texto_do_pr()
    {
        var workspace = await PrepareWithHarnessAsync();
        Write(workspace, ".spock/knowledge/acesso.md", "chave: AKIAIOSFODNN7EXAMPLE em C:\\Users\\alguem\\segredo.txt\n");

        var created = await DetectAsync();
        var section = IntelligenceNarrative.PullRequestSection(null, created)!;

        var item = Assert.Single(created.Items);
        Assert.NotNull(item.Reason);
        Assert.Equal(new ExecutionCounts(1, 0, 0, 1, 0, 1), created.Counts);
        Assert.Contains("Não commite sem revisar", section);
        Assert.Contains(".spock/knowledge/acesso.md", section);
        Assert.DoesNotContain("AKIAIOSFODNN7EXAMPLE", section);
        Assert.DoesNotContain("alguem", section);
    }

    [Fact]
    public async Task O_rascunho_do_pr_traz_contexto_e_regras_criados_e_nao_cria_commit()
    {
        var workspace = await PrepareWithHarnessAsync();
        Write(workspace, ".spock/knowledge/pagamentos.md", "# Pagamentos\n");
        Write(workspace, ".claude/rules/estilo.md", "Use nomes claros.\n");
        var commitsBefore = Git(_rig, workspace.WorkingDirectory, "rev-list", "--count", "HEAD");

        var created = await DetectAsync();
        var (_, body) = PullRequestDraftBuilder.Build(null, null, Branch, workspace.Intelligence, new PullRequestDraftSources(CreatedIntelligence: created));

        Assert.Contains("**Contexto criado durante a tarefa**", body);
        Assert.Contains("Conhecimento: `.spock/knowledge/pagamentos.md` (criado, pelo agente)", body);
        Assert.Contains("**Regras, skills e agentes criados durante a tarefa**", body);
        Assert.Contains("Ainda sem commit: 2 arquivo(s)", body);
        Assert.Equal(commitsBefore, Git(_rig, workspace.WorkingDirectory, "rev-list", "--count", "HEAD"));
    }

    [Fact]
    public async Task Sem_mudanca_real_as_secoes_novas_nao_aparecem()
    {
        var workspace = await PrepareWithHarnessAsync();
        var created = await DetectAsync();

        var (_, withCarry) = PullRequestDraftBuilder.Build(null, null, Branch, workspace.Intelligence, new PullRequestDraftSources(CreatedIntelligence: created));

        Assert.DoesNotContain("Contexto criado", withCarry);
        Assert.DoesNotContain("Regras, skills e agentes criados", withCarry);
        Assert.Null(IntelligenceNarrative.PullRequestSection(null, ExecutionIntelligence.Empty));
        Assert.Null(IntelligenceNarrative.PullRequestSection(new IntelligenceCarry(CarryStates.Reused, [], new CarryCounts(0, 0, 3, 0), null, ["Instale o Spock."], "ok"), created));
    }

    [Fact]
    public async Task Dependencias_so_aparecem_quando_ha_o_que_configurar_na_maquina()
    {
        var workspace = await PrepareWithHarnessAsync([new DatabaseDeclaration { Id = "loja", Engine = "postgres" }]);

        var section = IntelligenceNarrative.PullRequestSection(workspace.Intelligence)!;
        var without = IntelligenceNarrative.PullRequestSection(workspace.Intelligence! with { LocalSetup = [] })!;

        Assert.Contains("**Dependências** (nada disso é gravado no repositório)", section);
        Assert.Contains("Banco `loja`", section);
        Assert.DoesNotContain("Dependências", without);
    }

    [Fact]
    public async Task O_incorporado_ao_pr_conta_o_que_foi_commitado_no_preparo()
    {
        var workspace = await PrepareWithHarnessAsync();

        var counts = workspace.Intelligence!.Counts;

        Assert.Equal(CarryStates.Carried, workspace.Intelligence.State);
        Assert.Equal(counts.Created + counts.Updated, counts.InPullRequest);
        Assert.True(counts.InPullRequest > 0);
    }

    [Fact]
    public async Task Sem_ambiente_pronto_nao_ha_o_que_ler()
    {
        await PrepareWithHarnessAsync();

        Assert.Null(await _rig.Tasks.ExecutionIntelligenceAsync(_rig.ProjectId, "spock/outra-tarefa", CancellationToken.None));
    }

    [Fact]
    public async Task Fixture_de_contrato_da_inteligencia_criada_na_tarefa()
    {
        var workspace = await PrepareWithHarnessAsync();
        Write(workspace, ".claude/agents/revisor.md", "---\nname: revisor\n---\nRevise.\n");
        Git(_rig, workspace.WorkingDirectory, "add", "-A");
        Git(_rig, workspace.WorkingDirectory, "-c", "user.name=Pessoa", "-c", "user.email=pessoa@exemplo.test", "commit", "-q", "-m",
            "feat: agente\n\nCo-Authored-By: Claude <noreply@anthropic.com>");
        Write(workspace, ".spock/knowledge/pagamentos.md", "# Pagamentos\n");
        Write(workspace, ".spock/decisions/acesso.md", "chave: AKIAIOSFODNN7EXAMPLE\n");
        var handler = new TaskEnvironmentRequestHandler(_rig.Tasks);
        var asked = new System.Text.Json.Nodes.JsonObject { ["projectId"] = _rig.ProjectId, ["branch"] = Branch };

        var result = await handler.HandleAsync(ProtocolMethods.TaskEnvironmentIntelligence, new RequestParams(asked), CancellationToken.None);

        var text = result.ToJsonString(new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }).ReplaceLineEndings("\n");
        var path = ContractFiles.Path_("fixtures", "taskenv", "intelligence.json");
        if (Environment.GetEnvironmentVariable("MARILIZ_UPDATE_GOLDEN") == "1" || !File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text + "\n");
            return;
        }

        Assert.True(text == File.ReadAllText(path).ReplaceLineEndings("\n").TrimEnd(),
            "taskenv.intelligence: a resposta mudou. Se foi deliberado, regenere com MARILIZ_UPDATE_GOLDEN=1 e ajuste o Zod da interface.");
    }

    // ---- Recuperação em clone novo --------------------------------------------------------------------------------------------------

    private static MachineProbe Machine(bool command, params string[] variables) => new(_ => command, name => variables.Contains(name));

    [Fact]
    public async Task Num_clone_novo_o_comando_e_as_variaveis_dos_bancos_sao_conferidos_sem_executar_codigo_e_o_proximo_passo_e_dito()
    {
        await PrepareWithHarnessAsync([new DatabaseDeclaration { Id = "loja", Engine = "postgres" }]);
        var project = new LocalProjectFilesFactory().Open(_rig.Project.Root);

        var missing = IntelligenceInspector.Inspect(project, Machine(command: false, "LOJA_DB_HOST"));

        Assert.Contains(missing.Checks, check => check is { Id: "command", Status: CheckStatuses.Pending });
        var database = Assert.Single(missing.Checks, check => check.Id == "database:loja");
        Assert.Equal(CheckStatuses.Pending, database.Status);
        Assert.Contains("`LOJA_DB_NAME`", database.Detail);
        Assert.Contains("`LOJA_DB_PASSWORD`", database.Detail);
        Assert.DoesNotContain("`LOJA_DB_HOST`", database.Detail);
        Assert.Contains("Falta só preparar este computador", missing.NextStep);
        Assert.Equal(2, missing.Pending.Count);
        Assert.True(missing.Recovered > 0);

        var ready = IntelligenceInspector.Inspect(project, Machine(command: true, "LOJA_DB_HOST", "LOJA_DB_NAME", "LOJA_DB_USER", "LOJA_DB_PASSWORD"));

        Assert.All(ready.Checks, check => Assert.Equal(CheckStatuses.Ok, check.Status));
        Assert.Empty(ready.Pending);
        Assert.StartsWith("Nada a fazer", ready.NextStep);
    }

    [Fact]
    public async Task Sem_olhar_a_maquina_o_motor_nao_afirma_que_esta_tudo_certo()
    {
        await PrepareWithHarnessAsync([new DatabaseDeclaration { Id = "loja", Engine = "postgres" }]);

        var inspection = IntelligenceInspector.Inspect(new LocalProjectFilesFactory().Open(_rig.Project.Root));

        Assert.Contains(inspection.Checks, check => check is { Id: "command", Status: CheckStatuses.Pending });
        Assert.Contains(inspection.Pending, step => step.Contains("comando `spock`"));
        Assert.Contains(inspection.Pending, step => step.Contains("Banco `loja`"));
    }

    [Fact]
    public async Task Arquivo_editado_ou_com_segredo_no_clone_vira_atencao_com_o_proximo_passo_de_revisar()
    {
        await PrepareWithHarnessAsync();
        var rule = Directory.EnumerateFiles(Path.Combine(_rig.Project.Root, ".claude"), "*.md", SearchOption.AllDirectories).First();
        File.AppendAllText(rule, "\nedição à mão\n");

        var inspection = IntelligenceInspector.Inspect(new LocalProjectFilesFactory().Open(_rig.Project.Root), Machine(command: true));

        Assert.Equal(IntelligenceStates.Attention, inspection.State);
        Assert.Contains(inspection.Checks, check => check is { Id: "integrity", Status: CheckStatuses.Attention });
        Assert.StartsWith("Revise os arquivos", inspection.NextStep);
    }

    [Fact]
    public void Sem_harness_nao_ha_conferencia_nenhuma()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");

        var inspection = IntelligenceInspector.Inspect(new LocalProjectFilesFactory().Open(_rig.Project.Root), Machine(command: true));

        Assert.Equal(IntelligenceStates.NotApplied, inspection.State);
        Assert.Empty(inspection.Checks);
        Assert.Null(inspection.NextStep);
    }
}
