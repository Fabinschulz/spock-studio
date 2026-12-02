using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Permissions;
using Mariliz.Application.Workflows;

namespace Mariliz.Application.Tests;

public class RuleMatcherTests
{
    private const string Project = "p-0123456789ab";
    private const string Target = ".spock/decisions/ex-0123456789ab-impacto.md";
    private static readonly DateTimeOffset At = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private static PermissionRule Rule(string id = "rul-000000000001", string project = Project, string kind = ActionGovernance.FileWrite,
        string scope = PermissionPolicy.DecisionRecordScope, int version = PermissionPolicy.CurrentVersion, bool revoked = false) =>
        new(id, project, kind, scope, version, At, revoked ? At : null);

    private static JournalAction Action(string id = "act-um", string target = Target, string kind = ActionGovernance.FileWrite, string status = JournalAction.Proposed) =>
        new() { Id = id, Kind = kind, Target = target, Status = status };

    [Fact]
    public void Com_todas_as_acoes_cobertas_devolve_a_regra_de_cada_uma()
    {
        var match = RuleMatcher.Match(Project, [Action("act-um"), Action("act-dois", ".spock/decisions/ex-ffffffffffff-impacto.md")], [Rule()]);

        Assert.NotNull(match);
        Assert.Equal(["act-um", "act-dois"], match.ActionIds);
        Assert.Equal(["rul-000000000001"], match.RuleIds);
    }

    [Fact]
    public void Tudo_ou_nada_uma_acao_sem_regra_deixa_a_pausa_inteira_para_a_pessoa()
    {
        IReadOnlyList<JournalAction> actions = [Action("act-um"), Action("act-dois", target: "src/Program.cs")];

        Assert.Null(RuleMatcher.Match(Project, actions, [Rule()]));
        Assert.Null(RuleMatcher.Match(Project, [Action("act-um"), Action("act-dois", kind: "command.run")], [Rule()]));
    }

    [Fact]
    public void Pausa_sem_acoes_continua_manual()
    {
        Assert.Null(RuleMatcher.Match(Project, [], [Rule()]));
    }

    [Theory]
    [InlineData(JournalAction.Approved)]
    [InlineData(JournalAction.Skipped)]
    [InlineData(JournalAction.Executed)]
    [InlineData(JournalAction.Conflict)]
    public void So_ao_que_ainda_esta_proposto_a_regra_se_aplica(string status)
    {
        Assert.Null(RuleMatcher.Match(Project, [Action(status: status)], [Rule()]));
    }

    [Theory]
    [InlineData("src/Program.cs")]
    [InlineData(".claude/settings.json")]
    [InlineData(".spock/decisions/../../src/x.md")]
    [InlineData(".spock/decisions/ex-ffffffffffff.md")]
    [InlineData(".spock/decisions/outro-nome-impacto.md")]
    [InlineData("C:/Windows/x.md")]
    public void Alvo_fora_do_registro_de_decisao_do_motor_nao_casa(string target)
    {
        Assert.Null(RuleMatcher.Match(Project, [Action(target: target)], [Rule()]));
    }

    [Fact]
    public void Regra_revogada_de_outro_projeto_ou_de_outra_versao_da_politica_nao_vale()
    {
        Assert.Null(RuleMatcher.Match(Project, [Action()], [Rule(revoked: true)]));
        Assert.Null(RuleMatcher.Match(Project, [Action()], [Rule(project: "p-ffffffffffff")]));
        Assert.Null(RuleMatcher.Match(Project, [Action()], [Rule(version: PermissionPolicy.CurrentVersion + 1)]));
        Assert.Null(RuleMatcher.Match(Project, [Action()], [Rule(version: 0)]));
    }

    // O enum do schema tem tipos que o motor nunca executa: estar no enum não dá permissão.
    [Fact]
    public void Os_tipos_reservados_do_schema_nunca_casam_nem_com_a_regra_escrita_no_arquivo()
    {
        var schema = JsonNode.Parse(File.ReadAllText(ContractFiles.Path_("schemas", "ai", "approval.required.data.schema.json")))!;
        var kinds = schema["properties"]!["actions"]!["items"]!["properties"]!["kind"]!["enum"]!.AsArray().Select(node => node!.GetValue<string>()).ToList();
        var reserved = kinds.Where(kind => kind != ActionGovernance.FileWrite).ToList();
        Assert.Equal(["command.run", "dependency.install", "config.change", "migration.run", "external.write"], reserved);

        foreach (var kind in reserved)
        {
            Assert.Null(PermissionPolicy.ScopeFor(kind));
            // A linha pode ter sido escrita à mão, com o escopo certo ou com qualquer outro.
            foreach (var scope in new[] { PermissionPolicy.DecisionRecordScope, "tudo", "" })
                Assert.Null(RuleMatcher.Match(Project, [Action(kind: kind)], [Rule(kind: kind, scope: scope)]));
        }
    }

    [Fact]
    public void Regra_com_o_tipo_certo_e_o_escopo_trocado_nao_vale()
    {
        Assert.Null(RuleMatcher.Match(Project, [Action()], [Rule(scope: "qualquer-arquivo")]));
        Assert.Null(RuleMatcher.Match(Project, [Action()], [Rule(kind: "command.run")]));
    }

    [Fact]
    public void A_pausa_sinaliza_so_as_acoes_que_uma_regra_pode_cobrir()
    {
        var shown = ActionGovernance.ForEvent([Action("act-um"), Action("act-dois", target: "src/Program.cs"), Action("act-tres", kind: "command.run")]);

        Assert.True(shown[0]!["alwaysAllowable"]!.GetValue<bool>());
        Assert.Null(shown[1]!["alwaysAllowable"]);
        Assert.Null(shown[2]!["alwaysAllowable"]);
        Assert.Equal(PermissionPolicy.DecisionRecordScope, RuleMatcher.EligibleScope(Action()));
        Assert.Null(RuleMatcher.EligibleScope(Action(target: "src/Program.cs")));
    }

    [Fact]
    public void So_file_write_em_registro_de_decisao_e_permitivel()
    {
        Assert.Equal(PermissionPolicy.DecisionRecordScope, PermissionPolicy.ScopeFor(ActionGovernance.FileWrite));
        Assert.Equal(PermissionPolicy.DecisionRecordScope, PermissionPolicy.ScopeOf(Action()));
        Assert.Null(PermissionPolicy.ScopeOf(Action(target: "docs/a.md")));
        Assert.Null(PermissionPolicy.ScopeOf(Action(kind: "command.run")));
    }
}
