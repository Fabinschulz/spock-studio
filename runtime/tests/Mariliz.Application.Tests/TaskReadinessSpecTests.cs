using Mariliz.Application.Execution;
using Mariliz.Application.Harness;
using Mariliz.Application.Intelligence;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Conformance;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Core.Policy;
using Mariliz.Application.Integrations;
using Mariliz.Application.Readiness;
using Mariliz.Application.Repositories;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Integrations;
using Mariliz.Infrastructure.Readiness;

namespace Mariliz.Application.Tests;

// Onde a prontidão da tarefa fica guardada: o cache pequeno na máquina, a spec da tarefa na branch (que viaja no PR) e o comentário no ticket (o registro
// compartilhado antes de o ambiente existir). O que não se prova aqui: a branch de uma tarefa real, e um Jira de verdade recebendo o comentário.
public sealed class TaskReadinessSpecTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
    private const string Key = "APP-7";
    private const string Criteria = "Dado o pedido novo, quando salvar, então o canal de venda é gravado.";
    private const string ContractAnswer = "O endereço segue POST /api/pedidos, os campos de entrada e de saída continuam os mesmos e os erros voltam em JSON com o código de status.";
    private const string MigrationAnswer = "Os registros existentes serão migrados com um backfill noturno e o rollback é restaurar o backup feito antes da migração.";

    private readonly IntegrationHarness _h = new();
    private readonly TempProject _tree = TempProject.Dotnet();
    private readonly Target _target = new();
    private readonly Writer _writer = new();

    public TaskReadinessSpecTests()
    {
        _h.Clock.UtcNow = Now;
        _tree.Git("init", "-b", "main");
        _tree.Git("add", "-A");
        _tree.Git("-c", "commit.gpgsign=false", "-c", "user.name=t", "-c", "user.email=t@t.test", "commit", "-m", "inicio");
    }

    public void Dispose()
    {
        _tree.Dispose();
        _h.Dispose();
    }

    private sealed class Target : IReadinessSpecTarget
    {
        public string? Path { get; set; }

        public string? WorktreeOf(string projectId, string taskKey) => Path;
    }

    private sealed class Writer : IReadinessTicketWriter
    {
        public bool Available { get; set; } = true;
        public Exception? Failure { get; set; }
        public List<string> Texts { get; } = [];

        public ReadinessTicketTarget Resolve(string projectId, string taskKey) =>
            Available ? new(true, "Jira da equipe", null) : new(false, null, "Esta tarefa não tem um vínculo de tickets neste projeto.");

        public Task WriteAsync(string projectId, string taskKey, IReadOnlyList<RichBlock> body, CancellationToken ct)
        {
            if (Failure is not null) throw Failure;
            Texts.Add(ReadinessTicketComment.Flat(body));
            return Task.CompletedTask;
        }
    }

    private TaskReadinessService Service(string? localDir = null, IReadinessSpecTarget? target = null)
    {
        var records = new FileReadinessRecordStore(localDir ?? _h.DataDir);
        var spec = new ReadinessSpecService(new LocalProjectFilesFactory(), new GitExecutor(new SystemProcessRunner(), "x"), target ?? _target, records, _h.Clock);
        var note = new ReadinessTicketNote(_writer, records, _h.Clock, _h.Audit);
        return new TaskReadinessService(_h.Workspace, _h.Hub, new SpecBackedReadinessStore(new FileReadinessStore(localDir ?? _h.DataDir), spec), _h.Clock, null, null, null, records, spec, note);
    }

    private async Task Link(string description, string? criteria = Criteria, IReadOnlyList<WorkItemComment>? comments = null)
    {
        var link = await _h.LinkGitHubAsync();
        var data = new SyncedData();
        var detail = new WorkItemDetail(Comments: comments ?? [], AcceptanceCriteriaField: criteria is null ? null : new WorkItemCustomField("customfield_1", criteria));
        data.Upsert(new WorkItem(DataKinds.Issues, Key, "Alterar o endpoint de pedidos e a migração das colunas", "Story", "To Do", StatusCategories.Todo, ["ana"], [], Now.AddDays(-5),
            Now.AddDays(-1), null, null, null, "https://jira.test/browse/" + Key, [], Description: description, Detail: detail), Now);
        data.Record(new SyncExecution("sync-0000000000aa", Now, Now, SyncStatus.Succeeded, false, 1, 1, 1, 0, 0, null));
        new FileSyncedDataStore(_h.DataDir).Write(_h.ProjectId, link.Id, data);
    }

    private const string RiskyText = "Alterar o endpoint de pedidos e criar a migração das colunas da tabela de pedidos para guardar o canal de venda.";

    private static ReadinessAnswerInput Say(string text) => new(text, ReadinessOwners.Analyst, "Ana do negócio", null);

    private string SpecFolder => Path.Combine(_tree.Root, ".spock", "tasks", Key, "prontidao");

    private string[] SpecFiles() => Directory.Exists(SpecFolder) ? [.. Directory.GetFiles(SpecFolder, "*.md").OrderBy(path => path, StringComparer.Ordinal)] : [];

    private string LocalRounds() => Path.Combine(_h.DataDir, "projects", _h.ProjectId, "readiness", Key);

    private string[] LocalRoundFiles() => Directory.Exists(LocalRounds()) ? [.. Directory.GetFiles(LocalRounds(), "r????.json").Select(path => Path.GetFileName(path)).OrderBy(name => name, StringComparer.Ordinal)] : [];

    private string GitOut(params string[] args)
    {
        var start = new System.Diagnostics.ProcessStartInfo("git") { WorkingDirectory = _tree.Root, RedirectStandardOutput = true, UseShellExecute = false };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var process = System.Diagnostics.Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return output;
    }

    private static ReadinessQuestion Rule(ReadinessRound round, string rule) => round.Questions.Single(question => question.Rule == rule);

    // ----------------------------------------------------------------------------------------------------------------------------
    // Onde a pasta mora: no Harness do projeto, nunca em .specs/ e nunca com o nome fixo
    // ----------------------------------------------------------------------------------------------------------------------------

    private string RoundPathOf(ReadinessRound round, HarnessNaming naming) => ReadinessSpecPaths.FileOf(naming, round);

    [Fact]
    public async Task Projeto_com_o_nome_antigo_do_harness_recebe_a_spec_na_pasta_de_estado_dele()
    {
        await Link(RiskyText);
        Directory.CreateDirectory(Path.Combine(_tree.Root, ".mariliz"));
        _target.Path = _tree.Root;

        var view = await Service().EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);

        Assert.Equal(".mariliz/tasks/APP-7/prontidao", view.Record.Spec.Path);
        Assert.Equal(ReadinessSpecStates.Recorded, view.Record.Spec.State);
        Assert.True(File.Exists(Path.Combine(_tree.Root, RoundPathOf(view.Round!, HarnessNaming.Legacy))));
        Assert.False(Directory.Exists(Path.Combine(_tree.Root, ".spock")));
        var rebuilt = Service(Path.Combine(_h.DataDir, "outra-maquina")).Get(_h.ProjectId, Key);
        Assert.Equal(ReadinessStates.Blocked, rebuilt.State);
        Assert.Equal(view.Round!.Hash, rebuilt.Round!.Hash);
    }

    [Fact]
    public async Task Projeto_sem_harness_recebe_a_pasta_do_nome_novo_e_nada_alem_dela()
    {
        await Link(RiskyText);
        _target.Path = _tree.Root;

        var view = await Service().EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);

        Assert.Equal(".spock/tasks/APP-7/prontidao", view.Record.Spec.Path);
        Assert.Equal(["r0001-" + view.Round!.Hash[..8] + ".md"], SpecFiles().Select(Path.GetFileName));
        Assert.Equal([".spock/tasks/APP-7/prontidao/r0001-" + view.Round.Hash[..8] + ".md"], GitOut("show", "--name-only", "--format=", "HEAD").Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    [Fact]
    public async Task A_spec_da_tarefa_nao_cria_nem_toca_a_pasta_do_ciclo_de_especificacao_do_projeto()
    {
        await Link(RiskyText);
        _target.Path = _tree.Root;
        var files = new LocalProjectFilesFactory().Open(_tree.Root);

        await Service().EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);

        Assert.False(Directory.Exists(Path.Combine(_tree.Root, ".specs")));
        Assert.False(ProjectHarnessDetector.Detect(_h.ProjectId, files).SpecCycle);
        Assert.ThrowsAny<Exception>(() => files.WriteAtomic(".specs/features/pedido/spec.md", [1], WriteScope.TaskSpec));
        Assert.ThrowsAny<Exception>(() => files.WriteAtomic(".spock/tasks/APP-7/prontidao/qualquer.md", [1], WriteScope.TaskSpec));
        Assert.ThrowsAny<Exception>(() => files.WriteAtomic(".spock/tasks/APP-7/prontidao/../../../spock.yaml", [1], WriteScope.TaskSpec));
    }

    [Fact]
    public async Task Projeto_com_o_ciclo_de_especificacao_nao_ganha_rastro_falso_la_nem_vira_peca_do_harness()
    {
        await Link(RiskyText);
        var specFile = Path.Combine(_tree.Root, ".specs", "features", "pedido", "spec.md");
        Directory.CreateDirectory(Path.GetDirectoryName(specFile)!);
        await File.WriteAllTextAsync(specFile, "# Pedido\n");
        _target.Path = _tree.Root;
        var files = new LocalProjectFilesFactory().Open(_tree.Root);

        var view = await Service().EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);

        Assert.Equal("# Pedido\n", await File.ReadAllTextAsync(specFile));
        var path = RoundPathOf(view.Round!, HarnessNaming.Spock);
        Assert.False(ProjectHarnessDetector.IsHarnessFile(path));
        var harness = ProjectHarnessDetector.Detect(_h.ProjectId, files);
        Assert.True(harness.SpecCycle);
        var report = ProjectHarnessReport.Measure(harness, [new ReviewFile(path, null, FileStatuses.Added, 40, 0, true, null)]);
        Assert.Empty(report.Touched);
        Assert.False(report.SpecCycleTouched);
    }

    [Fact]
    public void A_pasta_da_tarefa_e_conhecimento_compartilhavel_fora_do_bloco_local_e_nao_conta_como_inteligencia_executada()
    {
        foreach (var naming in HarnessNaming.All)
        {
            var path = $"{naming.StateDirectory}/tasks/APP-7/prontidao/r0001-ab12cd34.md";

            Assert.Equal(IntelligenceCategories.Knowledge, IntelligencePolicy.Classify(path));
            Assert.True(IntelligencePolicy.IsShareable(IntelligencePolicy.Classify(path)));
            Assert.DoesNotContain(IntelligencePolicy.IgnoreLines, line => line.Contains("tasks", StringComparison.Ordinal) || path.StartsWith(line.TrimEnd('*'), StringComparison.Ordinal));
            // É o registro da tarefa, não conhecimento que a equipe criou durante o trabalho: o resumo de inteligência do PR não o lista.
            Assert.Null(IntelligencePolicy.ExecutionKind(path));
        }
    }

    [Fact]
    public void Levar_a_inteligencia_para_a_tarefa_e_guiado_pelo_lock_e_nao_mexe_na_pasta_da_tarefa()
    {
        var source = TempProject.Dotnet();
        try
        {
            var target = new LocalProjectFilesFactory().Open(_tree.Root);
            var specPath = ".spock/tasks/APP-7/prontidao/r0001-ab12cd34.md";
            target.WriteAtomic(specPath, [65], WriteScope.TaskSpec);

            var plan = HarnessCarryPlanner.Plan(new LocalProjectFilesFactory().Open(source.Root), target);

            Assert.DoesNotContain(plan.Writes, write => write.Path.Contains("/tasks/", StringComparison.Ordinal));
            Assert.DoesNotContain(plan.Items, item => item.Path.Contains("/tasks/", StringComparison.Ordinal));
            Assert.Equal([65], File.ReadAllBytes(Path.Combine(_tree.Root, specPath)));
        }
        finally
        {
            source.Dispose();
        }
    }


    // ----------------------------------------------------------------------------------------------------------------------------
    // Antes e depois de o ambiente existir
    // ----------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Sem_ambiente_o_historico_fica_no_cache_local_e_a_tela_diz_que_a_spec_ainda_nao_existe()
    {
        await Link(RiskyText);
        var service = Service();

        var view = await service.EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);
        view = await service.AnswerAsync(_h.ProjectId, Key, Rule(view.Round!, "contract_unspecified").Id, Say(ContractAnswer), "person", CancellationToken.None);

        Assert.Equal(ReadinessSpecStates.Pending, view.Record.Spec.State);
        Assert.Contains("ambiente da tarefa ainda não existe", view.Record.Spec.Reason);
        Assert.Equal(["r0001.json", "r0002.json"], LocalRoundFiles());
        Assert.Empty(SpecFiles());
        Assert.Equal(ReadinessStates.Blocked, service.Status(_h.ProjectId, Key).State);
    }

    [Fact]
    public async Task Com_ambiente_cada_rodada_vai_para_a_spec_em_markdown_legivel_e_num_commit_so_dela()
    {
        await Link(RiskyText);
        _target.Path = _tree.Root;
        var service = Service();

        var view = await service.EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);
        _h.Clock.UtcNow = Now.AddMinutes(5);
        view = await service.AnswerAsync(_h.ProjectId, Key, Rule(view.Round!, "contract_unspecified").Id, Say(ContractAnswer), "person", CancellationToken.None);

        var files = SpecFiles();
        Assert.Equal(2, files.Length);
        Assert.Matches(@"r0001-[0-9a-f]{8}\.md$", files[0]);
        Assert.Matches(@"r0002-[0-9a-f]{8}\.md$", files[1]);
        var text = File.ReadAllText(files[1]);
        Assert.Contains("# Tarefa APP-7: prontidão para implementar, rodada 2", text);
        Assert.Contains("Estado: **Impedida", text);
        Assert.Contains("Por que importa:", text);
        Assert.Contains("Quem costuma responder:", text);
        Assert.Contains("quem respondeu: Ana do negócio", text);
        Assert.Contains("fonte: analista de negócio", text);
        Assert.Contains(ContractAnswer, text);
        Assert.Contains("## Registro da rodada", text);
        Assert.Equal(ReadinessSpecStates.Recorded, view.Record.Spec.State);
        Assert.Equal(".spock/tasks/APP-7/prontidao", view.Record.Spec.Path);
        Assert.Equal(2, view.Record.Spec.Rounds);
        Assert.False(string.IsNullOrEmpty(view.Record.Spec.Commit));
        Assert.Contains("chore(spock): registra a prontidão da tarefa APP-7", GitOut("log", "-1", "--format=%B"));
        Assert.Equal("", GitOut("status", "--porcelain").Trim());
    }

    [Fact]
    public async Task Depois_de_na_spec_o_cache_local_guarda_so_a_ultima_rodada_e_a_barreira_continua_valendo()
    {
        await Link(RiskyText);
        _target.Path = _tree.Root;
        var service = Service();

        var view = await service.EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);
        view = await service.AnswerAsync(_h.ProjectId, Key, Rule(view.Round!, "contract_unspecified").Id, Say(ContractAnswer), "person", CancellationToken.None);

        Assert.Equal(["r0002.json"], LocalRoundFiles());
        Assert.Equal([1, 2], view.History.Select(item => item.Round));
        var gate = service.Status(_h.ProjectId, Key);
        Assert.Equal(ReadinessStates.Blocked, gate.State);
        Assert.Equal(view.BlockingOpen, gate.BlockingOpen);
        Assert.True(gate.BlockingOpen > 0);
    }

    [Fact]
    public async Task Quando_o_ambiente_passa_a_existir_o_historico_que_so_estava_na_maquina_vai_para_a_spec()
    {
        await Link(RiskyText);
        var service = Service();
        var view = await service.EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);
        await service.AnswerAsync(_h.ProjectId, Key, Rule(view.Round!, "contract_unspecified").Id, Say(ContractAnswer), "person", CancellationToken.None);
        Assert.Empty(SpecFiles());

        _target.Path = _tree.Root;
        await service.SyncAsync(_h.ProjectId, Key, CancellationToken.None);

        Assert.Equal(2, SpecFiles().Length);
        Assert.Equal(["r0002.json"], LocalRoundFiles());
        var after = service.Get(_h.ProjectId, Key);
        Assert.Equal([1, 2], after.History.Select(item => item.Round));
        Assert.Equal(ReadinessSpecStates.Recorded, after.Record.Spec.State);
    }

    [Fact]
    public async Task O_cache_se_reconstroi_da_spec_quando_o_disco_local_e_perdido()
    {
        await Link(RiskyText);
        _target.Path = _tree.Root;
        var service = Service();
        var view = await service.EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);
        view = await service.AnswerAsync(_h.ProjectId, Key, Rule(view.Round!, "contract_unspecified").Id, Say(ContractAnswer), "person", CancellationToken.None);
        Directory.Delete(LocalRounds(), recursive: true);

        var rebuilt = Service().Get(_h.ProjectId, Key);

        Assert.Equal(2, rebuilt.Round!.Round);
        Assert.Equal([1, 2], rebuilt.History.Select(item => item.Round));
        Assert.Equal(view.BlockingOpen, rebuilt.BlockingOpen);
        Assert.Contains(ContractAnswer, Rule(rebuilt.Round, "contract_unspecified").Answers.Single().Text);
        Assert.Equal(ReadinessStates.Blocked, Service().Status(_h.ProjectId, Key).State);
    }

    [Fact]
    public async Task Sem_cache_nem_spec_o_comentario_do_spock_no_ticket_mantem_a_barreira_mas_nunca_libera()
    {
        var marker = "spock-prontidao: APP-7 rodada=3 estado=blocked obrigatorias=2 hash=ab12cd34";
        await Link(RiskyText, comments: [new WorkItemComment("conta do Spock", Now, "Spock: tarefa impedida (rodada 3).\n" + marker)]);
        var service = Service();

        var gate = service.Status(_h.ProjectId, Key);
        var view = service.Get(_h.ProjectId, Key);

        Assert.True(gate.Evaluated);
        Assert.Equal(ReadinessStates.Blocked, gate.State);
        Assert.Equal(2, gate.BlockingOpen);
        Assert.Contains("segue barrada", view.Reason!.Message);
        Assert.Null(view.Round);
        Assert.Throws<EngineException>(() => ReadinessGateGuard.Require(service, _h.ProjectId, Key, "levá-la ao agente"));
    }

    [Fact]
    public async Task Um_comentario_que_diz_pronta_nao_libera_nada_porque_qualquer_pessoa_escreve_no_ticket()
    {
        var marker = "spock-prontidao: APP-7 rodada=3 estado=implementable obrigatorias=0 hash=ab12cd34";
        await Link(RiskyText, comments: [new WorkItemComment("alguém", Now, marker)]);
        var service = Service();

        var gate = service.Status(_h.ProjectId, Key);

        Assert.False(gate.Evaluated);
        Assert.Equal(ReadinessStates.NotAssessed, gate.State);
    }

    [Fact]
    public async Task O_comentario_do_proprio_spock_nao_conta_como_texto_do_ticket_para_as_regras()
    {
        var own = "Spock: contrato. " + ContractAnswer + "\n" + "spock-prontidao: APP-7 rodada=1 estado=blocked obrigatorias=2 hash=ab12cd34";
        await Link(RiskyText, comments: [new WorkItemComment("conta do Spock", Now, own)]);

        var view = await Service().EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);

        Assert.Equal(ReadinessQuestionStatuses.Open, Rule(view.Round!, "contract_unspecified").Status);
    }

    // ----------------------------------------------------------------------------------------------------------------------------
    // Duas pessoas ao mesmo tempo
    // ----------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Duas_pessoas_que_respondem_ao_mesmo_tempo_geram_arquivos_diferentes_e_a_leitura_junta_sem_perder_resposta()
    {
        await Link(RiskyText);
        _target.Path = _tree.Root;
        var anaDir = Path.Combine(_h.DataDir, "outra-maquina");
        var ana = Service();
        var first = await ana.EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);
        Directory.CreateDirectory(Path.Combine(anaDir, "projects", _h.ProjectId, "readiness", Key));
        // A segunda pessoa tem a rodada 1 (veio pelo Git) e responde à outra pergunta na cópia dela, sem ver a resposta da primeira.
        var bruno = Service(anaDir, new Target());
        foreach (var file in Directory.GetFiles(LocalRounds(), "r0001.json")) File.Copy(file, Path.Combine(anaDir, "projects", _h.ProjectId, "readiness", Key, "r0001.json"));
        _h.Clock.UtcNow = Now.AddMinutes(10);
        var brunoView = await bruno.AnswerAsync(_h.ProjectId, Key, Rule(first.Round!, "data_migration_unspecified").Id,
            new ReadinessAnswerInput(MigrationAnswer, ReadinessOwners.SystemOwner, "Bruno do time dono", null), "person", CancellationToken.None);
        _h.Clock.UtcNow = Now.AddMinutes(11);
        await ana.AnswerAsync(_h.ProjectId, Key, Rule(first.Round!, "contract_unspecified").Id, Say(ContractAnswer), "person", CancellationToken.None);
        // O Git junta as duas pastas: o arquivo da rodada 2 de Bruno chega à branch ao lado do de Ana, com outro nome.
        var brunoFile = ReadinessSpecPaths.FileOf(HarnessNaming.Spock, brunoView.Round!);
        var target = Path.Combine(_tree.Root, brunoFile.Replace('/', Path.DirectorySeparatorChar));
        File.WriteAllText(target, ReadinessSpecFile.Render(brunoView.Round!));

        Assert.Equal(3, SpecFiles().Length);
        var merged = Service().Get(_h.ProjectId, Key);

        Assert.Equal([1, 2], merged.History.Select(item => item.Round));
        Assert.Equal(ReadinessTriggers.Merge, merged.Round!.Trigger);
        Assert.Contains(ContractAnswer, Rule(merged.Round, "contract_unspecified").Answers.Single().Text);
        Assert.Contains(MigrationAnswer, Rule(merged.Round, "data_migration_unspecified").Answers.Single().Text);
        Assert.Equal(ReadinessStates.Implementable, merged.State);
        Assert.Equal(0, merged.BlockingOpen);
        // A leitura é a mesma em qualquer máquina e a rodada seguinte parte da junção.
        Assert.Equal(merged.Round.Hash, Service().Get(_h.ProjectId, Key).Round!.Hash);
        var next = await Service().EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);
        Assert.Equal(ReadinessStates.Implementable, next.State);
    }

    [Fact]
    public void Editar_o_texto_de_cima_da_rodada_nao_muda_o_que_o_spock_le_e_editar_o_registro_a_invalida()
    {
        var round = SealedRound();
        var text = ReadinessSpecFile.Render(round);

        var textEdited = text.Replace("# Tarefa APP-7", "# Tarefa APP-7 (comentário do revisor)");
        var recordEdited = text.Replace("\"risk\":\"high\"", "\"risk\":\"low\"");

        Assert.Equal(round.Hash, ReadinessSpecFile.TryParse(textEdited)!.Hash);
        Assert.NotEqual(text, recordEdited);
        Assert.Null(ReadinessSpecFile.TryParse(recordEdited));
        Assert.Null(ReadinessSpecFile.TryParse("# outro arquivo qualquer"));
    }

    // ----------------------------------------------------------------------------------------------------------------------------
    // Segredo e caminho desta máquina
    // ----------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Resposta_com_segredo_ou_caminho_desta_maquina_e_recusada_antes_de_gravar_em_qualquer_lugar()
    {
        await Link(RiskyText);
        _target.Path = _tree.Root;
        var service = Service();
        var view = await service.EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);
        var contract = Rule(view.Round!, "contract_unspecified").Id;

        var secret = await Assert.ThrowsAsync<EngineException>(() => service.AnswerAsync(_h.ProjectId, Key, contract,
            Say("O token é ghp_abcdefghijklmnopqrstuvwxyz0123456789 e o endereço é POST /api/pedidos"), "person", CancellationToken.None));
        var path = await Assert.ThrowsAsync<EngineException>(() => service.AnswerAsync(_h.ProjectId, Key, contract,
            Say(@"O contrato está em C:\Users\fabio\projetos\pedidos\contrato.yaml e não muda."), "person", CancellationToken.None));
        var unixPath = await Assert.ThrowsAsync<EngineException>(() => service.AnswerAsync(_h.ProjectId, Key, contract,
            Say("O contrato está em /home/fabio/projetos/pedidos/contrato.yaml e não muda."), "person", CancellationToken.None));
        var dismissal = await Assert.ThrowsAsync<EngineException>(() => service.DismissAsync(_h.ProjectId, Key, contract,
            @"Já está em C:\Users\fabio\notas.txt e foi combinado com o time.", null, "person", CancellationToken.None));

        Assert.Equal(ReadinessErrors.AnswerHasSecret, secret.Code);
        Assert.Contains("tire o valor", secret.Message);
        Assert.Equal(ReadinessErrors.AnswerHasMachinePath, path.Code);
        Assert.Contains("caminho relativo", path.Message);
        Assert.Equal(ReadinessErrors.AnswerHasMachinePath, unixPath.Code);
        Assert.Equal(ReadinessErrors.AnswerHasMachinePath, dismissal.Code);
        Assert.Equal(["r0001.json"], LocalRoundFiles());
        Assert.Single(SpecFiles());
        Assert.DoesNotContain("ghp_", string.Concat(SpecFiles().Select(File.ReadAllText)));
    }

    [Fact]
    public async Task Caminho_absoluto_que_vem_do_proprio_ticket_e_tirado_antes_de_ir_para_a_spec_e_para_o_comentario()
    {
        await Link(RiskyText + @" O contrato antigo está em C:\Users\fabio\projetos\pedidos\contrato.yaml e em /home/fabio/api/contrato.yaml.");
        _target.Path = _tree.Root;
        var service = Service();

        var view = await service.EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);
        var preview = service.TicketPreview(_h.ProjectId, Key);

        var onDisk = string.Concat(SpecFiles().Select(File.ReadAllText));
        Assert.DoesNotContain("fabio", onDisk);
        Assert.DoesNotContain("fabio", preview.Text);
        Assert.DoesNotContain("fabio", view.Summary ?? "");
        Assert.Equal(ReadinessSpecStates.Recorded, view.Record.Spec.State);
    }

    [Fact]
    public async Task A_spec_recusa_a_rodada_que_ainda_assim_traga_segredo_ou_caminho_e_diz_o_que_fazer()
    {
        await Link(RiskyText);
        _target.Path = _tree.Root;
        var records = new FileReadinessRecordStore(_h.DataDir);
        var spec = new ReadinessSpecService(new LocalProjectFilesFactory(), new GitExecutor(new SystemProcessRunner(), "x"), _target, records, _h.Clock);
        var round = SealedRound(why: @"O contrato fica em C:\Users\fabio\pedidos\contrato.yaml");

        var state = await spec.SyncAsync(_h.ProjectId, Key, [round], CancellationToken.None);

        Assert.Equal(ReadinessSpecStates.Refused, state.State);
        Assert.Contains("caminho absoluto desta máquina", state.Reason);
        Assert.Contains("reavalie", state.Reason);
        Assert.Empty(SpecFiles());
        Assert.Equal("inicio", GitOut("log", "--format=%s").Trim());
    }

    // ----------------------------------------------------------------------------------------------------------------------------
    // Comentário no ticket
    // ----------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task O_comentario_so_vai_ao_ticket_com_confirmacao_sobre_a_previa_e_uma_vez_por_rodada()
    {
        await Link(RiskyText);
        var service = Service();
        var view = await service.EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);

        var preview = service.TicketPreview(_h.ProjectId, Key);
        Assert.Contains("Spock: tarefa impedida (rodada 1)", preview.Text);
        Assert.Contains("Perguntas obrigatórias em aberto:", preview.Text);
        Assert.Contains("Quem costuma responder:", preview.Text);
        Assert.Contains($"spock-prontidao: APP-7 rodada=1 estado=blocked obrigatorias={view.BlockingOpen} hash={view.Round!.Hash[..8]}", preview.Text);
        Assert.DoesNotContain("\u2014", preview.Text);
        Assert.DoesNotContain("\u2013", preview.Text);
        Assert.Empty(_writer.Texts);

        var notConfirmed = await Assert.ThrowsAsync<EngineException>(() => service.RegisterInTicketAsync(_h.ProjectId, Key, 1, preview.Hash, false, CancellationToken.None));
        var changed = await Assert.ThrowsAsync<EngineException>(() => service.RegisterInTicketAsync(_h.ProjectId, Key, 1, new string('0', 64), true, CancellationToken.None));
        Assert.Equal(ReadinessErrors.TicketNotConfirmed, notConfirmed.Code);
        Assert.Equal(ReadinessErrors.TicketPreviewChanged, changed.Code);
        Assert.Empty(_writer.Texts);

        var registered = await service.RegisterInTicketAsync(_h.ProjectId, Key, 1, preview.Hash, true, CancellationToken.None);
        var repeated = await Assert.ThrowsAsync<EngineException>(() => service.RegisterInTicketAsync(_h.ProjectId, Key, 1, preview.Hash, true, CancellationToken.None));

        Assert.Single(_writer.Texts);
        Assert.Equal(preview.Text, _writer.Texts[0]);
        Assert.Equal(ReadinessTicketStates.Registered, registered.Record.Ticket.State);
        Assert.Equal(1, registered.Record.Ticket.Round);
        Assert.Equal(ReadinessErrors.TicketAlreadyRegistered, repeated.Code);
        Assert.Single(_writer.Texts);
        Assert.True(service.TicketPreview(_h.ProjectId, Key).AlreadyRegistered);
        Assert.Contains(_h.Audit.Entries, entry => entry.Action == Mariliz.Application.Audit.AuditActions.ReadinessTicketComment);
    }

    [Fact]
    public async Task Uma_rodada_nova_gera_outro_comentario_e_a_previa_de_uma_rodada_antiga_nao_vale()
    {
        await Link(RiskyText);
        var service = Service();
        var view = await service.EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);
        var first = service.TicketPreview(_h.ProjectId, Key);
        await service.RegisterInTicketAsync(_h.ProjectId, Key, 1, first.Hash, true, CancellationToken.None);
        _h.Clock.UtcNow = Now.AddMinutes(5);
        await service.AnswerAsync(_h.ProjectId, Key, Rule(view.Round!, "contract_unspecified").Id, Say(ContractAnswer), "person", CancellationToken.None);

        var stale = await Assert.ThrowsAsync<EngineException>(() => service.RegisterInTicketAsync(_h.ProjectId, Key, 1, first.Hash, true, CancellationToken.None));
        var second = service.TicketPreview(_h.ProjectId, Key);
        await service.RegisterInTicketAsync(_h.ProjectId, Key, 2, second.Hash, true, CancellationToken.None);

        Assert.Equal(ReadinessErrors.TicketRoundChanged, stale.Code);
        Assert.False(second.AlreadyRegistered);
        Assert.Contains("Respondido até aqui:", second.Text);
        Assert.Contains("quem respondeu: Ana do negócio", second.Text);
        Assert.Equal(2, _writer.Texts.Count);
    }

    [Fact]
    public async Task Falha_do_provedor_fica_dita_na_tela_e_o_spock_nao_repete_sozinho()
    {
        await Link(RiskyText);
        var service = Service();
        await service.EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);
        var preview = service.TicketPreview(_h.ProjectId, Key);
        _writer.Failure = new EngineException("JIRA_FAILED", "O Jira não respondeu.");

        var failed = await service.RegisterInTicketAsync(_h.ProjectId, Key, 1, preview.Hash, true, CancellationToken.None);

        Assert.Equal(ReadinessTicketStates.Failed, failed.Record.Ticket.State);
        Assert.Contains("O Jira não respondeu.", failed.Record.Ticket.Reason);
        Assert.Contains("Confira o ticket", failed.Record.Ticket.Reason);
        Assert.Empty(_writer.Texts);

        _writer.Failure = null;
        var again = await service.RegisterInTicketAsync(_h.ProjectId, Key, 1, preview.Hash, true, CancellationToken.None);

        Assert.Equal(ReadinessTicketStates.Registered, again.Record.Ticket.State);
        Assert.Single(_writer.Texts);
    }

    [Fact]
    public async Task Envio_interrompido_sem_resposta_fica_como_enviando_e_manda_conferir_o_ticket()
    {
        await Link(RiskyText);
        var service = Service();
        await service.EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);
        var preview = service.TicketPreview(_h.ProjectId, Key);
        _writer.Failure = new TimeoutException("conexão cortada");

        await Assert.ThrowsAsync<TimeoutException>(() => service.RegisterInTicketAsync(_h.ProjectId, Key, 1, preview.Hash, true, CancellationToken.None));

        var state = service.Get(_h.ProjectId, Key).Record.Ticket;
        Assert.Equal(ReadinessTicketStates.Sending, state.State);
        Assert.Contains("pode ter chegado", state.Reason);
    }

    [Fact]
    public async Task O_comentario_que_o_ticket_sincronizado_ja_traz_conta_como_registrado()
    {
        await Link(RiskyText);
        var service = Service();
        var view = await service.EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);
        var line = ReadinessTicketComment.MarkerLine(view.Round!);
        await Link(RiskyText, comments: [new WorkItemComment("conta do Spock", Now, "Spock: tarefa impedida.\n" + line)]);

        var preview = Service().TicketPreview(_h.ProjectId, Key);

        Assert.True(preview.AlreadyRegistered);
    }

    [Fact]
    public async Task Sem_vinculo_de_ticket_o_botao_nao_existe_e_o_registro_e_recusado()
    {
        await Link(RiskyText);
        _writer.Available = false;
        var service = Service();
        var view = await service.EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);
        var preview = service.TicketPreview(_h.ProjectId, Key);

        var refused = await Assert.ThrowsAsync<EngineException>(() => service.RegisterInTicketAsync(_h.ProjectId, Key, 1, preview.Hash, true, CancellationToken.None));

        Assert.False(view.Record.Ticket.Available);
        Assert.Contains("vínculo de tickets", view.Record.Ticket.Unavailable);
        Assert.Equal(ReadinessErrors.TicketUnavailable, refused.Code);
        Assert.Empty(_writer.Texts);
    }

    [Fact]
    public async Task O_comentario_nao_inventa_nome_de_pessoa_nem_travessao()
    {
        await Link(RiskyText);
        var service = Service();
        var view = await service.EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);
        await service.AnswerAsync(_h.ProjectId, Key, Rule(view.Round!, "contract_unspecified").Id,
            new ReadinessAnswerInput(ContractAnswer, ReadinessOwners.Customer, null, null), "person", CancellationToken.None);

        var text = service.TicketPreview(_h.ProjectId, Key).Text;

        Assert.Contains("quem respondeu: Sem dado", text);
        Assert.DoesNotContain("Ana", text);
        Assert.DoesNotContain("\u2014", text);
        Assert.DoesNotContain("\u2013", text);
    }

    // ----------------------------------------------------------------------------------------------------------------------------
    // A barreira continua valendo
    // ----------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_barreira_continua_igual_com_a_spec_o_cache_compactado_e_o_ticket_registrado()
    {
        await Link(RiskyText);
        _target.Path = _tree.Root;
        var service = Service();
        var view = await service.EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);
        await service.RegisterInTicketAsync(_h.ProjectId, Key, 1, service.TicketPreview(_h.ProjectId, Key).Hash, true, CancellationToken.None);
        var contract = Rule(view.Round!, "contract_unspecified");
        var migration = Rule(view.Round!, "data_migration_unspecified");

        await service.AnswerAsync(_h.ProjectId, Key, contract.Id, Say(ContractAnswer), "person", CancellationToken.None);
        Assert.Throws<EngineException>(() => ReadinessGateGuard.Require(service, _h.ProjectId, Key, "levá-la ao agente"));
        var final = await service.AnswerAsync(_h.ProjectId, Key, migration.Id, Say(MigrationAnswer), "person", CancellationToken.None);

        Assert.Equal(ReadinessStates.Implementable, final.State);
        ReadinessGateGuard.Require(service, _h.ProjectId, Key, "levá-la ao agente");
        Assert.Equal(["r0003.json"], LocalRoundFiles());
        Assert.Equal(3, SpecFiles().Length);
    }

    [Fact]
    public async Task Os_formatos_novos_do_protocolo_estao_nos_golden_que_a_interface_confere()
    {
        await Link(RiskyText);
        _target.Path = _tree.Root;
        var service = Service();
        var view = await service.EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);
        var preview = service.TicketPreview(_h.ProjectId, Key);
        var registered = await service.RegisterInTicketAsync(_h.ProjectId, Key, 1, preview.Hash, true, CancellationToken.None);

        GoldenFixtures.Check("task-readiness-recorded", Scrub(GoldenFixtures.Normalize(IntegrationJson.Node(registered)!, _h.ProjectId, _h.Project.Root)));
        GoldenFixtures.Check("task-readiness-ticket-preview", Scrub(GoldenFixtures.Normalize(IntegrationJson.Node(preview)!, _h.ProjectId, _h.Project.Root)));
        Assert.Equal(view.Round!.Hash, registered.Round!.Hash);
    }

    private static System.Text.Json.Nodes.JsonNode Scrub(System.Text.Json.Nodes.JsonNode node) =>
        System.Text.Json.Nodes.JsonNode.Parse(System.Text.RegularExpressions.Regex.Replace(node.ToJsonString(), "[0-9a-f]{40}", new string('0', 40)))!;

    private ReadinessRound SealedRound(string why = "O contrato muda e quem consome precisa saber.")
    {
        var question = new ReadinessQuestion("contract_unspecified", "contract_unspecified", ReadinessOrigins.Rule, true, "Qual é o contrato da mudança?", why,
            [ReadinessOwners.SystemOwner], null, ReadinessQuestionStatuses.Open, null, 1, null, null, []);
        var round = new ReadinessRound(ReadinessContract.Round, _h.ProjectId, Key, 1, null, Now, ReadinessTriggers.Initial, "person", new string('a', 64), ReadinessContract.RuleSet,
            ReadinessStates.Blocked, new ReadinessImpact(true, "api", "high", [], null, null, null, "rules", []), [question], ["contract_unspecified"], [],
            new ReadinessModelResult(ReadinessModelStates.NotRequested, null, 0), "");
        return round with { Hash = ReadinessHash.Of(round) };
    }
}
