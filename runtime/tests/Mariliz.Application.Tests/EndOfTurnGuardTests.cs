using System.Text.RegularExpressions;
using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Quality.Rules;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// INT-05: o hook de fim de turno do Claude Code. Em silêncio quando não há o que dizer (conversa, investigação, árvore sem alteração) e,
// quando há, no máximo uma reabertura por estado pendente da árvore. Só lê: git em modo leitura e a pasta de dados do Spock.
public sealed partial class EndOfTurnGuardTests : IDisposable
{
    private const string Root = "pasta-do-projeto";
    private readonly IntegrationHarness _h = new();
    private readonly FileReviewStore _reviews;
    private readonly FileEndOfTurnStore _state;
    private int _sequence;
    private bool? _hasChanges = true;
    private ChangeSet _tree = Tree(("src/Pay.cs", "var total = 1;"));
    private int _statusCalls;
    private int _readCalls;
    private Exception? _readFails;

    public EndOfTurnGuardTests()
    {
        _reviews = new FileReviewStore(_h.DataDir);
        _state = new FileEndOfTurnStore(_h.DataDir);
    }

    public void Dispose() => _h.Dispose();

    private EndOfTurnGuard Guard() => new(
        (_, _) => { _statusCalls++; return Task.FromResult(_hasChanges); },
        (_, _) =>
        {
            _readCalls++;
            return _readFails is null ? Task.FromResult(_tree) : Task.FromException<ChangeSet>(_readFails);
        },
        _reviews, _state);

    private Task<EndOfTurnResult> Run(bool stopHookActive = false) => Guard().EvaluateAsync(_h.ProjectId, Root, stopHookActive, CancellationToken.None);

    private static ChangeSet Tree(params (string Path, string Added)[] files) => new(ReviewModes.WorkingTree, "feat/frete", "aaaa", null, null,
        [.. files.Select(file => new ChangedFile(file.Path, null, FileStatuses.Modified, 1, 0,
            [new DiffHunk(1, null, [new DiffLine('+', null, 1, file.Added)])], null))], [], 0, false, [], "git version 2.45");

    private ReviewFinding Finding(string title = "Credencial na alteração", string path = "src/Pay.cs", int? line = 12, string? mode = null)
    {
        var id = "f-" + (++_sequence).ToString("x12");
        return new ReviewFinding(id, ReviewRules.SecretProvider, "rev-000000000000", _h.ProjectId, path, line, line, true, FindingCategories.Security,
            QualitySeverities.High, FindingConfidences.Confirmed, title, "Uma credencial de provedor entrou nas linhas alteradas.",
            new FindingEvidence("key = \"abc-segredo-de-teste\"", EvidenceRelations.AddedLine, "diff", null, []),
            "Nenhuma credencial no código.", "Há uma credencial.", "Tire do código e use o cofre.", null, null, "engine", "detector", FindingStatuses.Open,
            _h.Clock.UtcNow, mode);
    }

    private ReviewRecord Save(string mode, string? treeId, string verdict = ReviewVerdicts.Approved, params ReviewFinding[] findings)
    {
        var id = "rev-" + (++_sequence).ToString("x12");
        var created = _h.Clock.UtcNow.AddMinutes(-5);
        var list = findings.Select(finding => finding with { ReviewId = id }).ToList();
        var record = new ReviewRecord(ReviewContract.Version, id, _h.ProjectId, mode, "feat/frete", null, null, "aaaa", created, created.AddSeconds(5), verdict,
            "Resumo do motor.", new ReviewCounts(1, 1, list.Count, list.Count, 0, 0, new Dictionary<string, int>()), [], list, [], [], [], [], [], TreeId: treeId);
        _reviews.Save(record);
        return record;
    }

    private ReviewRecord SaveFresh(string verdict = ReviewVerdicts.Approved, params ReviewFinding[] findings) =>
        Save(ReviewModes.WorkingTree, TreeIdentity.Of(_tree), verdict, findings);

    [Fact]
    public async Task Sem_alteracao_na_arvore_nao_diz_nada_e_nem_le_o_diff()
    {
        _hasChanges = false;

        var result = await Run();

        Assert.False(result.Block);
        Assert.Null(result.Reason);
        Assert.Equal(1, _statusCalls);
        Assert.Equal(0, _readCalls);
    }

    [Fact]
    public async Task Alteracao_que_o_git_lista_mas_a_revisao_nao_le_nao_diz_nada()
    {
        _tree = Tree();

        Assert.False((await Run()).Block);
    }

    [Fact]
    public async Task Com_alteracao_e_sem_revisao_lembra_de_revisar()
    {
        var result = await Run();

        Assert.True(result.Block);
        Assert.Contains("spock_review_changes", result.Reason);
        Assert.Equal([EndOfTurnSignals.ReviewMissing], result.Signals);
        Assert.DoesNotContain("spock_version_check", result.Reason);
    }

    [Fact]
    public async Task Revisao_de_antes_da_ultima_alteracao_nao_vale_e_o_lembrete_diz_isso()
    {
        Save(ReviewModes.WorkingTree, TreeIdentity.Of(Tree(("src/Pay.cs", "var total = 0;"))));

        var result = await Run();

        Assert.True(result.Block);
        Assert.Equal([EndOfTurnSignals.ReviewStale], result.Signals);
        Assert.Contains("spock_review_changes", result.Reason);
    }

    [Fact]
    public async Task Revisao_sem_identidade_de_arvore_e_a_de_ramo_nunca_valem_como_frescas()
    {
        Save(ReviewModes.WorkingTree, treeId: null);
        Save(ReviewModes.Branch, TreeIdentity.Of(_tree));

        Assert.True((await Run()).Block);
    }

    [Fact]
    public async Task Revisao_fresca_e_aprovada_deixa_encerrar()
    {
        SaveFresh();

        Assert.False((await Run()).Block);
    }

    [Fact]
    public async Task Revisao_fresca_rejeitada_devolve_os_achados_bloqueantes_sem_o_trecho()
    {
        SaveFresh(ReviewVerdicts.Rejected, Finding(mode: RuleModes.Blocking));

        var result = await Run();

        Assert.True(result.Block);
        Assert.Equal([EndOfTurnSignals.BlockingFindings], result.Signals);
        Assert.Contains("src/Pay.cs:12", result.Reason);
        Assert.Contains("Credencial na alteração", result.Reason);
        Assert.Contains("1 achado", result.Reason);
        Assert.DoesNotContain("abc-segredo-de-teste", result.Reason);
    }

    [Fact]
    public async Task Achado_ja_decidido_pela_pessoa_nao_reabre_o_agente()
    {
        var finding = Finding(mode: RuleModes.Blocking);
        var review = SaveFresh(ReviewVerdicts.Rejected, finding);
        new ReviewDecisionService(_h.Workspace, _reviews, _h.Clock, _h.Audit)
            .DecideFinding(_h.ProjectId, review.Id, review.Findings[0].Id, FindingDecisions.FalsePositive, "Valor de exemplo da documentação.");

        Assert.False((await Run()).Block);
    }

    [Fact]
    public async Task Lista_de_achados_e_cortada_e_o_resto_vira_contagem()
    {
        SaveFresh(ReviewVerdicts.Rejected, [.. Enumerable.Range(1, 8).Select(index => Finding($"Achado {index}", line: index, mode: RuleModes.Blocking))]);

        var result = await Run();

        Assert.Contains("8 achados", result.Reason);
        Assert.Contains("e mais 3", result.Reason);
        Assert.Equal(5, ListedLines(result.Reason!));
    }

    [Fact]
    public async Task Segunda_tentativa_sobre_a_mesma_pendencia_nao_reabre()
    {
        Assert.True((await Run()).Block);

        var second = await Run();

        Assert.False(second.Block);
    }

    [Fact]
    public async Task Revisao_rejeitada_tambem_so_reabre_uma_vez()
    {
        SaveFresh(ReviewVerdicts.Rejected, Finding(mode: RuleModes.Blocking));
        Assert.True((await Run()).Block);

        Assert.False((await Run()).Block);
    }

    [Fact]
    public async Task Alteracao_nova_depois_do_lembrete_e_outra_pendencia()
    {
        Assert.True((await Run()).Block);
        _tree = Tree(("src/Pay.cs", "var total = 2;"));

        Assert.True((await Run()).Block);
    }

    [Fact]
    public async Task Gancho_ja_ativo_nao_diz_nada_nem_toca_no_git_nem_grava_estado()
    {
        var result = await Run(stopHookActive: true);

        Assert.False(result.Block);
        Assert.Equal(0, _statusCalls);
        Assert.Equal(0, _readCalls);
        Assert.True((await Run()).Block);
    }

    [Fact]
    public async Task Sem_git_ou_com_leitura_que_falha_nao_diz_nada()
    {
        _hasChanges = null;
        Assert.False((await Run()).Block);

        _hasChanges = true;
        _readFails = new EngineException("REVIEW_NOT_A_REPOSITORY", "A pasta do projeto não é um repositório git.");
        Assert.False((await Run()).Block);
    }

    [Fact]
    public async Task Manifesto_alterado_acrescenta_a_conferencia_de_versao()
    {
        _tree = Tree(("src/Loja/Loja.csproj", "<PackageReference Include=\"X\" Version=\"1.0.0\" />"));

        var result = await Run();

        Assert.Contains("spock_version_check", result.Reason);
        Assert.Contains(EndOfTurnSignals.VersionCheck, result.Signals);
    }

    [Theory]
    [InlineData("package.json")]
    [InlineData("web/package.json")]
    [InlineData("requirements-dev.txt")]
    [InlineData("pyproject.toml")]
    [InlineData("go.mod")]
    [InlineData("Cargo.toml")]
    [InlineData("global.json")]
    [InlineData("Directory.Packages.props")]
    [InlineData(".nvmrc")]
    public async Task Os_manifestos_conhecidos_pedem_a_conferencia_de_versao(string path)
    {
        _tree = Tree((path, "x"));

        Assert.Contains(EndOfTurnSignals.VersionCheck, (await Run()).Signals);
    }

    [Fact]
    public async Task Alteracao_maior_acrescenta_o_convite_para_propor_conhecimento_e_a_pequena_nao()
    {
        var small = await Run();
        Assert.DoesNotContain("spock_knowledge_propose", small.Reason);

        _tree = Tree(("src/A.cs", "a"), ("src/B.cs", "b"), ("src/C.cs", "c"));
        var large = await Run();

        Assert.Contains("spock_knowledge_propose", large.Reason);
        Assert.Contains(EndOfTurnSignals.KnowledgePropose, large.Signals);
    }

    [Fact]
    public async Task Revisao_rejeitada_nao_acrescenta_convites_alem_dos_achados()
    {
        _tree = Tree(("src/A.cs", "a"), ("src/B.cs", "b"), ("package.json", "c"));
        SaveFresh(ReviewVerdicts.Rejected, Finding(mode: RuleModes.Blocking));

        var result = await Run();

        Assert.DoesNotContain("spock_knowledge_propose", result.Reason);
        Assert.Equal([EndOfTurnSignals.BlockingFindings], result.Signals);
    }

    // Sem caminho absoluto, sem trecho de código e sem segredo: o que sai do hook é redigido pelo código, não pelo modelo.
    [Fact]
    public async Task O_texto_nunca_leva_caminho_absoluto_trecho_de_codigo_nem_segredo()
    {
        _tree = Tree(("src/A.cs", "var chave = \"ghp_0123456789abcdef0123456789abcdef0123\";"), ("package.json", "x"), ("src/C.cs", "y"));
        var reasons = new List<string?> { (await Run()).Reason };
        _tree = Tree(("src/Pay.cs", "var chave = \"AKIAIOSFODNN7EXAMPLE\";"));
        SaveFresh(ReviewVerdicts.Rejected, Finding("Credencial: AKIAIOSFODNN7EXAMPLE", mode: RuleModes.Blocking));
        reasons.Add((await Run()).Reason);

        foreach (var reason in reasons)
        {
            Assert.NotNull(reason);
            Assert.DoesNotMatch(AbsolutePath(), reason);
            Assert.DoesNotContain("ghp_", reason);
            Assert.DoesNotContain("var chave", reason);
            Assert.DoesNotContain(Root, reason);
            Assert.DoesNotContain(_h.DataDir, reason);
            Assert.DoesNotContain("\u2014", reason);
            Assert.DoesNotContain("AKIAIOSFODNN7EXAMPLE", reason);
        }
    }

    [Fact]
    public async Task O_estado_fica_na_pasta_de_dados_e_so_guarda_a_identidade_da_arvore()
    {
        await Run();

        var file = Directory.EnumerateFiles(_h.DataDir, "*", SearchOption.AllDirectories).Single(path => path.Contains("ide-stop"));
        var text = File.ReadAllText(file);
        Assert.Contains(TreeIdentity.Of(_tree), text);
        Assert.DoesNotContain("var total", text);
        Assert.DoesNotContain("Pay.cs", text);
    }

    [Fact]
    public async Task O_estado_guarda_so_as_pendencias_recentes()
    {
        for (var index = 0; index < FileEndOfTurnStore.MaxEntries + 5; index++)
        {
            _tree = Tree(("src/Pay.cs", $"var total = {index};"));
            Assert.True((await Run()).Block);
        }

        var file = Directory.EnumerateFiles(_h.DataDir, "*", SearchOption.AllDirectories).Single(path => path.Contains("ide-stop"));
        Assert.Equal(FileEndOfTurnStore.MaxEntries, Regex.Matches(File.ReadAllText(file), "tree-").Count);
    }

    private static int ListedLines(string reason) => reason.Split('\n').Count(line => line.StartsWith("- ", StringComparison.Ordinal) && !line.StartsWith("- e mais", StringComparison.Ordinal));

    [GeneratedRegex(@"[A-Za-z]:[\\/]|(^|\s)/(home|Users|tmp|var|etc)/")]
    private static partial Regex AbsolutePath();
}
