using Mariliz.Application.Audit;
using Mariliz.Application.Execution;
using Mariliz.Application.Permissions;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Infrastructure.Permissions;

namespace Mariliz.Application.Tests;

public class PermissionRuleStoreTests : IDisposable
{
    private const string Project = "p-0123456789ab";
    private static readonly DateTimeOffset At = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private readonly string _dataRoot = Directory.CreateTempSubdirectory("mariliz-rules-").FullName;
    private readonly MemoryAudit _audit = new();

    public void Dispose() => Directory.Delete(_dataRoot, recursive: true);

    private FilePermissionRuleStore Store() => new(_dataRoot, _audit);

    private string RulesFile(string project = Project) => Path.Combine(_dataRoot, "projects", project, "permission-rules.json");

    private static PermissionRule Candidate(string id = "rul-000000000001", string project = Project) =>
        new(id, project, ActionGovernance.FileWrite, PermissionPolicy.DecisionRecordScope, PermissionPolicy.CurrentVersion, At, null);

    [Fact]
    public void Sem_arquivo_nao_ha_regras()
    {
        Assert.Empty(Store().List(Project));
        Assert.False(File.Exists(RulesFile()), "ler não cria arquivo");
    }

    [Fact]
    public void A_regra_gravada_volta_igual_numa_instancia_nova()
    {
        var (rule, created) = Store().Activate(Candidate());

        Assert.True(created);
        var read = Assert.Single(Store().List(Project));
        Assert.Equal(rule, read);
        Assert.Equal(("rul-000000000001", Project, ActionGovernance.FileWrite, PermissionPolicy.DecisionRecordScope), (read.Id, read.ProjectId, read.Kind, read.Scope));
        Assert.Null(read.RevokedAt);
    }

    [Fact]
    public void Ativar_de_novo_o_mesmo_tipo_devolve_a_regra_que_existe()
    {
        var store = Store();
        var first = store.Activate(Candidate("rul-000000000001"));

        var second = store.Activate(Candidate("rul-000000000002"));

        Assert.True(first.Created);
        Assert.False(second.Created);
        Assert.Equal("rul-000000000001", second.Rule.Id);
        Assert.Single(store.List(Project));
    }

    [Fact]
    public void Revogar_marca_a_data_guarda_o_registro_e_a_proxima_ativacao_cria_outra_regra()
    {
        var store = Store();
        store.Activate(Candidate("rul-000000000001"));

        var revoked = store.Revoke(Project, "rul-000000000001", At.AddHours(1));

        Assert.NotNull(revoked);
        Assert.Equal(At.AddHours(1), revoked.RevokedAt);
        Assert.False(revoked.IsActive);
        Assert.False(Assert.Single(store.List(Project)).IsActive);

        var again = store.Activate(Candidate("rul-000000000002"));
        Assert.True(again.Created);
        Assert.Equal(["rul-000000000001", "rul-000000000002"], store.List(Project).Select(rule => rule.Id));
    }

    [Fact]
    public void Revogar_regra_inexistente_ou_ja_revogada_devolve_nulo()
    {
        var store = Store();
        store.Activate(Candidate());

        Assert.Null(store.Revoke(Project, "rul-ffffffffffff", At));
        Assert.NotNull(store.Revoke(Project, "rul-000000000001", At));
        Assert.Null(store.Revoke(Project, "rul-000000000001", At.AddHours(1)));
        Assert.Equal(At, Assert.Single(store.List(Project)).RevokedAt);
    }

    [Fact]
    public void Cada_projeto_tem_o_seu_arquivo()
    {
        var store = Store();
        store.Activate(Candidate());

        Assert.Empty(store.List("p-ffffffffffff"));
        Assert.True(File.Exists(RulesFile()));
    }

    [Fact]
    public void Identificador_de_projeto_fora_do_formato_e_recusado_antes_de_tocar_o_disco()
    {
        var store = Store();

        Assert.Equal("INVALID_PARAMS", Assert.Throws<EngineException>(() => store.List("../fora")).Code);
        Assert.Equal("INVALID_PARAMS", Assert.Throws<EngineException>(() => store.Activate(Candidate(project: "p-1"))).Code);
        Assert.Equal("INVALID_PARAMS", Assert.Throws<EngineException>(() => store.Revoke("", "rul-000000000001", At)).Code);
    }

    [Fact]
    public async Task Ativacoes_ao_mesmo_tempo_deixam_uma_so_regra_ativa()
    {
        var store = Store();

        var results = await Task.WhenAll(Enumerable.Range(1, 24).Select(index =>
            Task.Run(() => store.Activate(Candidate($"rul-{index:x12}")))));

        Assert.Equal(1, results.Count(result => result.Created));
        var winner = Assert.Single(store.List(Project));
        Assert.All(results, result => Assert.Equal(winner.Id, result.Rule.Id));
    }

    [Fact]
    public void Arquivo_ilegivel_vai_para_quarentena_conta_como_sem_regra_e_fica_auditado()
    {
        var store = Store();
        store.Activate(Candidate());
        File.WriteAllText(RulesFile(), "{ isto não é JSON");

        Assert.Empty(store.List(Project));

        Assert.False(File.Exists(RulesFile()));
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(RulesFile())!, "permission-rules.json.corrupt-*"));
        var entry = Assert.Single(_audit.Entries);
        Assert.Equal(AuditActions.PermissionRuleFileQuarantined, entry.Action);
        Assert.Contains(Project, entry.Detail, StringComparison.Ordinal);
        // Uma regra nova começa de um arquivo limpo.
        Assert.True(store.Activate(Candidate("rul-000000000002")).Created);
        Assert.Single(store.List(Project));
    }

    [Fact]
    public void Lista_com_item_nulo_tambem_e_quarentena()
    {
        Store().Activate(Candidate());
        File.WriteAllText(RulesFile(), "[null]");

        Assert.Empty(Store().List(Project));
        Assert.Single(_audit.Entries);
    }

    [Fact]
    public void Arquivo_ausente_nao_e_auditado_como_quarentena()
    {
        Store().List(Project);

        Assert.Empty(_audit.Entries);
    }
}
