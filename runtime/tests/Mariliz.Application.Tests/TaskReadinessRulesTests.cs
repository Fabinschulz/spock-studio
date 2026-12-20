using Mariliz.Application.Boot;
using Mariliz.Application.Execution;
using Mariliz.Application.Readiness;

namespace Mariliz.Application.Tests;

// A decisão de prontidão sem disco, rede nem modelo: o mesmo ticket com as mesmas respostas dá o mesmo resultado. O que se prova é a regra do dono:
// tarefa que mexe no sistema e não diz o que precisa fica Impedida, pergunta bloqueante aberta nunca libera, resposta vazia ou evasiva não conta,
// e toda mudança fica registrada na rodada em que aconteceu.
public sealed class TaskReadinessRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);

    private const string ContractAnswer =
        "O endereço segue POST /api/pedidos, os campos de entrada e de saída continuam os mesmos e os erros voltam em JSON com o código de status.";

    private const string MigrationAnswer =
        "Os registros existentes serão migrados com um backfill noturno e o rollback é restaurar o backup feito antes da migração.";

    private static RuleContext Context(string title, string description, string criteria = "", ReadinessMap? map = null,
        IReadOnlyList<ReadinessBlocker>? blockers = null, IReadOnlyList<string>? comments = null, IReadOnlyList<string>? remoteLinks = null)
    {
        var ticket = new ReadinessTicket("APP-7", title, "Story", description, criteria, comments ?? [], [], [], remoteLinks ?? [], blockers ?? [], [], "hash-" + title.Length);
        return new RuleContext(ticket, TaskSignalReader.Read(ticket.Ask), map ?? new ReadinessMap(true, 6, 0, 0), []);
    }

    private static RuleContext Risky() => Context(
        "Alterar o endpoint de pedidos e a migração das colunas",
        "Alterar o endpoint de pedidos e criar a migração das colunas da tabela de pedidos para guardar o canal de venda.");

    private static ReadinessAnswerInput Say(string text, string source = ReadinessOwners.Analyst) => new(text, source, "Ana do negócio", null);

    private static ReadinessQuestion Question(Evaluation evaluation, string rule) => evaluation.Questions.Single(question => question.Rule == rule && question.ParentId is null);

    [Fact]
    public void Tarefa_que_muda_contrato_e_dados_sem_dizer_o_que_precisa_fica_impedida_com_as_perguntas_certas()
    {
        var evaluation = ReadinessEvaluator.Evaluate(Risky(), [], 1);

        Assert.Equal(ReadinessStates.Blocked, evaluation.State);
        Assert.True(evaluation.Impact.HasImpact);
        Assert.Equal("rules_and_map", evaluation.Impact.Basis);
        Assert.Contains(evaluation.Questions, question => question.Rule == "criteria_missing" && question.Blocking);
        var contract = Question(evaluation, "contract_unspecified");
        var migration = Question(evaluation, "data_migration_unspecified");
        Assert.True(contract.Blocking && migration.Blocking);
        Assert.All(new[] { contract, migration }, question =>
        {
            Assert.Equal(ReadinessOrigins.Rule, question.Origin);
            Assert.Equal(ReadinessQuestionStatuses.Open, question.Status);
            Assert.False(string.IsNullOrWhiteSpace(question.Why));
            Assert.NotEmpty(question.Owners);
            Assert.Equal(1, question.OpenedInRound);
        });
    }

    [Fact]
    public void Quem_costuma_responder_vem_de_papeis_e_nunca_de_nome_de_pessoa()
    {
        var evaluation = ReadinessEvaluator.Evaluate(Risky(), [], 1);

        var allowed = new HashSet<string>(ReadinessOwners.All, StringComparer.Ordinal);
        Assert.All(evaluation.Questions.SelectMany(question => question.Owners), owner => Assert.Contains(owner, allowed));
    }

    [Fact]
    public void Investigacao_somente_leitura_nao_tem_impacto_e_nao_gera_pergunta()
    {
        var context = Context("Entender por que o frete calcula errado", "Investigar a origem do cálculo do frete, sem alterar nada no código.");

        var evaluation = ReadinessEvaluator.Evaluate(context, [], 1);

        Assert.Equal(ReadinessStates.NoImpact, evaluation.State);
        Assert.False(evaluation.Impact.HasImpact);
        Assert.Empty(evaluation.Questions);
        Assert.Contains(evaluation.Impact.Notes, note => note.Contains("investigação") || note.Contains("leitura"));
    }

    [Fact]
    public void Mudanca_pequena_sem_sinal_de_impacto_nao_e_impedida_e_o_texto_diz_que_isso_nao_prova_ausencia()
    {
        var context = Context("Corrigir o texto do botão de salvar", "Corrigir a grafia do botão de salvar na tela de cadastro de produto.");

        var evaluation = ReadinessEvaluator.Evaluate(context, [], 1);

        Assert.Equal(ReadinessStates.NoImpact, evaluation.State);
        Assert.Contains(evaluation.Impact.Notes, note => note.Contains("Não prova", StringComparison.OrdinalIgnoreCase) || note.Contains("não prova", StringComparison.Ordinal));
    }

    [Fact]
    public void Mapa_que_nao_respondeu_e_dito_como_sem_dado_e_nao_como_zero()
    {
        var evaluation = ReadinessEvaluator.Evaluate(Context(Risky().Ticket.Title, Risky().Ticket.Description, map: ReadinessMap.Unknown), [], 1);

        Assert.Null(evaluation.Impact.Dependents);
        Assert.Null(evaluation.Impact.Tests);
        Assert.Null(evaluation.Impact.EvidenceFiles);
        Assert.Equal("rules", evaluation.Impact.Basis);
        Assert.Contains(evaluation.Impact.Notes, note => note.Contains("Sem dado"));
    }

    [Fact]
    public void Mesmo_ticket_dois_resultados_iguais()
    {
        var first = ReadinessEvaluator.Evaluate(Risky(), [], 1);
        var second = ReadinessEvaluator.Evaluate(Risky(), [], 1);

        Assert.Equal(first.State, second.State);
        Assert.Equal(first.Questions.Select(question => question.Id), second.Questions.Select(question => question.Id));
        Assert.Equal(first.Questions.Select(question => question.Text), second.Questions.Select(question => question.Text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("não sei")]
    [InlineData("N/A")]
    [InlineData("depois")]
    [InlineData("ok")]
    [InlineData("a definir")]
    public void Resposta_vazia_ou_evasiva_fica_registrada_mas_nao_conta(string answer)
    {
        var context = Risky();
        var evaluation = ReadinessEvaluator.Evaluate(context, [], 1);
        var contract = Question(evaluation, "contract_unspecified");

        var (questions, opened, closed) = ReadinessEvaluator.Answer(evaluation.Questions, contract.Id, Say(answer), context, Now, "person", 2);

        var after = questions.Single(question => question.Id == contract.Id);
        Assert.Equal(ReadinessQuestionStatuses.Open, after.Status);
        Assert.Empty(opened);
        Assert.Empty(closed);
        var entry = Assert.Single(after.Answers);
        Assert.False(entry.Valid);
        Assert.False(entry.Sufficient);
        Assert.False(string.IsNullOrWhiteSpace(entry.Note));
    }

    [Fact]
    public void Resposta_que_repete_a_pergunta_ou_leva_segredo_nao_conta()
    {
        var context = Risky();
        var evaluation = ReadinessEvaluator.Evaluate(context, [], 1);
        var contract = Question(evaluation, "contract_unspecified");

        var repeated = ReadinessEvaluator.Answer(evaluation.Questions, contract.Id, Say(contract.Text), context, Now, "person", 2).Questions.Single(q => q.Id == contract.Id);
        var secret = ReadinessEvaluator.Answer(evaluation.Questions, contract.Id, Say("A chave é ghp_abcdefghijklmnopqrstuvwxyz0123456789 e o endereço é POST /api/pedidos"), context, Now, "person", 2)
            .Questions.Single(q => q.Id == contract.Id);

        Assert.Equal(ReadinessQuestionStatuses.Open, repeated.Status);
        Assert.False(repeated.Answers.Single().Valid);
        Assert.Equal(ReadinessQuestionStatuses.Open, secret.Status);
        Assert.False(secret.Answers.Single().Valid);
        Assert.DoesNotContain("ghp_", secret.Answers.Single().Text);
    }

    [Fact]
    public void Resposta_suficiente_fecha_a_pergunta_com_quem_respondeu_e_quando()
    {
        var context = Risky();
        var evaluation = ReadinessEvaluator.Evaluate(context, [], 1);
        var contract = Question(evaluation, "contract_unspecified");

        var (questions, _, closed) = ReadinessEvaluator.Answer(evaluation.Questions, contract.Id, Say(ContractAnswer, ReadinessOwners.SystemOwner), context, Now, "person", 2);

        var after = questions.Single(question => question.Id == contract.Id);
        Assert.Equal(ReadinessQuestionStatuses.Answered, after.Status);
        Assert.Equal(2, after.ClosedInRound);
        Assert.Equal("person", after.ClosedBy);
        Assert.Contains(contract.Id, closed);
        var entry = Assert.Single(after.Answers);
        Assert.True(entry.Valid && entry.Sufficient);
        Assert.Equal(Now, entry.At);
        Assert.Equal(ReadinessOwners.SystemOwner, entry.Source);
        Assert.Equal("Ana do negócio", entry.Who);
    }

    [Fact]
    public void Resposta_valida_mas_incompleta_gera_pergunta_de_seguimento_ligada_a_original_e_o_estado_segue_impedido()
    {
        var context = Risky();
        var evaluation = ReadinessEvaluator.Evaluate(context, [], 1);
        var migration = Question(evaluation, "data_migration_unspecified");

        var (questions, opened, _) = ReadinessEvaluator.Answer(evaluation.Questions, migration.Id, Say("Os registros existentes continuam como estão na base atual."), context, Now, "person", 2);

        var followUp = Assert.Single(questions, question => question.ParentId == migration.Id);
        Assert.Contains(followUp.Id, opened);
        Assert.Equal(ReadinessQuestionStatuses.Open, followUp.Status);
        Assert.True(followUp.Blocking);
        Assert.Contains("desfazer", followUp.Text);
        Assert.Equal(ReadinessQuestionStatuses.Answered, questions.Single(question => question.Id == migration.Id).Status);
        var next = ReadinessEvaluator.Evaluate(context, questions, 2);
        Assert.Equal(ReadinessStates.Blocked, next.State);
    }

    [Fact]
    public void Seguimento_respondido_por_completo_fecha_a_cadeia()
    {
        var context = Risky();
        var evaluation = ReadinessEvaluator.Evaluate(context, [], 1);
        var migration = Question(evaluation, "data_migration_unspecified");
        var first = ReadinessEvaluator.Answer(evaluation.Questions, migration.Id, Say("Os registros existentes continuam como estão na base atual."), context, Now, "person", 2).Questions;
        var followUp = first.Single(question => question.ParentId == migration.Id);

        var second = ReadinessEvaluator.Answer(first, followUp.Id, Say("Se der errado, o rollback é restaurar o backup feito antes da migração."), context, Now.AddMinutes(5), "person", 3).Questions;

        Assert.Equal(ReadinessQuestionStatuses.Answered, second.Single(question => question.Id == followUp.Id).Status);
        Assert.DoesNotContain(second, question => question.Status == ReadinessQuestionStatuses.Open && ReadinessEvaluator.RootId(second, question) == migration.Id);
    }

    [Fact]
    public void Seguimentos_tem_limite_e_depois_a_pergunta_fica_aberta_dizendo_o_que_falta()
    {
        var context = Risky();
        var questions = ReadinessEvaluator.Evaluate(context, [], 1).Questions;
        var current = questions.Single(question => question.Rule == "data_migration_unspecified");
        var round = 1;
        for (var step = 0; step < ReadinessEvaluator.MaxFollowUps + 3; step++)
        {
            var open = questions.FirstOrDefault(question => question.Status == ReadinessQuestionStatuses.Open && ReadinessEvaluator.RootId(questions, question) == current.Id);
            if (open is null) break;
            questions = ReadinessEvaluator.Answer(questions, open.Id, Say("Tudo continua como está hoje na base atual."), context, Now, "person", ++round).Questions;
        }

        var chain = questions.Where(question => ReadinessEvaluator.RootId(questions, question) == current.Id).ToList();
        Assert.True(chain.Count <= ReadinessEvaluator.MaxFollowUps + 1);
        var stuck = chain.Single(question => question.Status == ReadinessQuestionStatuses.Open);
        Assert.Contains(stuck.Answers, answer => answer.Note is not null && answer.Note.Contains("continua impedida"));
    }

    [Fact]
    public void Pergunta_bloqueante_aberta_nunca_libera_e_so_depois_de_todas_a_tarefa_fica_implementavel()
    {
        var context = Context(Risky().Ticket.Title, Risky().Ticket.Description, "Dado o pedido novo, quando salvar, então o canal de venda é gravado.");
        var evaluation = ReadinessEvaluator.Evaluate(context, [], 1);
        Assert.Equal(ReadinessStates.Blocked, evaluation.State);
        var questions = evaluation.Questions;

        var contract = Question(evaluation, "contract_unspecified");
        questions = ReadinessEvaluator.Answer(questions, contract.Id, Say(ContractAnswer), context, Now, "person", 2).Questions;
        Assert.Equal(ReadinessStates.Blocked, ReadinessEvaluator.Evaluate(context, questions, 2).State);

        var migration = Question(evaluation, "data_migration_unspecified");
        questions = ReadinessEvaluator.Answer(questions, migration.Id, Say(MigrationAnswer), context, Now, "person", 3).Questions;
        var final = ReadinessEvaluator.Evaluate(context, questions, 3);

        Assert.Equal(ReadinessStates.Implementable, final.State);
        Assert.DoesNotContain(final.Questions, question => question is { Blocking: true, Status: ReadinessQuestionStatuses.Open });
    }

    [Fact]
    public void Pergunta_opcional_aberta_nao_impede_a_tarefa()
    {
        var context = Context("Alterar tudo do cadastro de produto ponta a ponta",
            "Alterar o cadastro de produto em todos os módulos para guardar o canal de venda de cada item.",
            "Dado um produto novo, quando salvar, então o canal de venda aparece na listagem.");

        var evaluation = ReadinessEvaluator.Evaluate(context, [], 1);

        var broad = Question(evaluation, "scope_broad");
        Assert.False(broad.Blocking);
        Assert.Equal(ReadinessQuestionStatuses.Open, broad.Status);
        Assert.Equal(ReadinessStates.Implementable, evaluation.State);
    }

    private static RuleContext Broad() => Context("Alterar tudo do cadastro de produto ponta a ponta",
        "Alterar o cadastro de produto em todos os módulos para guardar o canal de venda de cada item.",
        "Dado um produto novo, quando salvar, então o canal de venda aparece na listagem.");

    [Fact]
    public void Pergunta_obrigatoria_nao_se_dispensa_nem_com_motivo_escrito_e_a_tarefa_segue_impedida()
    {
        var evaluation = ReadinessEvaluator.Evaluate(Risky(), [], 1);
        var contract = Question(evaluation, "contract_unspecified");
        Assert.True(contract.Blocking);

        var refused = Assert.Throws<EngineException>(() => ReadinessEvaluator.Dismiss(evaluation.Questions, contract.Id,
            "A mudança não expõe nada novo e o time dono já confirmou isso em reunião.", "Ana", Now, "person", 2));

        Assert.Equal(ReadinessErrors.RequiredNotDismissable, refused.Code);
        Assert.Equal(ReadinessQuestionStatuses.Open, evaluation.Questions.Single(question => question.Id == contract.Id).Status);
        Assert.Equal(ReadinessStates.Blocked, evaluation.State);
    }

    [Fact]
    public void Pergunta_opcional_se_dispensa_com_motivo_de_20_caracteres_e_o_motivo_fica_registrado()
    {
        var evaluation = ReadinessEvaluator.Evaluate(Broad(), [], 1);
        var broad = Question(evaluation, "scope_broad");
        Assert.False(broad.Blocking);

        var (questions, closed) = ReadinessEvaluator.Dismiss(evaluation.Questions, broad.Id,
            "O escopo foi fechado com o time na reunião de planejamento.", "Ana", Now, "person", 2);

        var dismissed = questions.Single(question => question.Id == broad.Id);
        Assert.Equal(ReadinessQuestionStatuses.Dismissed, dismissed.Status);
        Assert.Equal([broad.Id], closed);
        var entry = Assert.Single(dismissed.Answers);
        Assert.Equal(ReadinessAnswerKinds.Dismiss, entry.Kind);
        Assert.Equal("O escopo foi fechado com o time na reunião de planejamento.", entry.Text);
        Assert.Equal("Ana", entry.Who);
    }

    [Theory]
    [InlineData("")]
    [InlineData("não precisa")]
    [InlineData("a definir")]
    public void Motivo_curto_ou_evasivo_nao_dispensa_nem_a_opcional(string reason)
    {
        var evaluation = ReadinessEvaluator.Evaluate(Broad(), [], 1);
        var broad = Question(evaluation, "scope_broad");

        var refused = Assert.Throws<EngineException>(() => ReadinessEvaluator.Dismiss(evaluation.Questions, broad.Id, reason, null, Now, "person", 2));

        Assert.Equal(ReadinessErrors.ReasonInvalid, refused.Code);
    }

    [Fact]
    public void Dispensar_uma_opcional_nao_libera_a_tarefa_que_ainda_tem_obrigatoria()
    {
        var context = Context("Alterar tudo do endpoint de pedidos e a migração ponta a ponta",
            "Alterar o endpoint de pedidos em todos os módulos e criar a migração das colunas da tabela de pedidos para guardar o canal de venda.");
        var evaluation = ReadinessEvaluator.Evaluate(context, [], 1);
        var optional = evaluation.Questions.First(question => !question.Blocking);

        var (questions, _) = ReadinessEvaluator.Dismiss(evaluation.Questions, optional.Id, "Fora desta entrega, decidido com o time de negócio.", null, Now, "person", 2);

        Assert.Contains(questions, question => question.Blocking && question.Status == ReadinessQuestionStatuses.Open);
        Assert.Equal(ReadinessQuestionStatuses.Dismissed, questions.Single(question => question.Id == optional.Id).Status);
    }

    [Fact]
    public void Pergunta_fechada_nao_aceita_nova_resposta_e_pergunta_inexistente_e_dita()
    {
        var context = Risky();
        var evaluation = ReadinessEvaluator.Evaluate(context, [], 1);
        var contract = Question(evaluation, "contract_unspecified");
        var answered = ReadinessEvaluator.Answer(evaluation.Questions, contract.Id, Say(ContractAnswer), context, Now, "person", 2).Questions;

        var closedError = Assert.Throws<EngineException>(() => ReadinessEvaluator.Answer(answered, contract.Id, Say(ContractAnswer), context, Now, "person", 3));
        var missing = Assert.Throws<EngineException>(() => ReadinessEvaluator.Answer(answered, "q-nao-existe", Say(ContractAnswer), context, Now, "person", 3));

        Assert.Equal(ReadinessErrors.QuestionClosed, closedError.Code);
        Assert.Equal(ReadinessErrors.QuestionNotFound, missing.Code);
    }

    [Fact]
    public void Ticket_completado_fecha_sozinho_as_perguntas_e_o_registro_diz_que_foi_o_ticket()
    {
        var evaluation = ReadinessEvaluator.Evaluate(Risky(), [], 1);
        var completed = Context(Risky().Ticket.Title, Risky().Ticket.Description + " " + ContractAnswer + " " + MigrationAnswer,
            "Dado o pedido novo, quando salvar, então o canal de venda é gravado.");

        var next = ReadinessEvaluator.Evaluate(completed, evaluation.Questions, 2);

        Assert.Equal(ReadinessStates.Implementable, next.State);
        Assert.All(next.Questions.Where(question => question.Origin == ReadinessOrigins.Rule), question =>
        {
            Assert.Equal(ReadinessQuestionStatuses.Resolved, question.Status);
            Assert.Equal("ticket", question.ClosedBy);
            Assert.Equal(2, question.ClosedInRound);
        });
        Assert.NotEmpty(next.Closed);
    }

    [Fact]
    public void Dependencia_aberta_pergunta_pelo_item_e_dependencia_concluida_nao_pergunta()
    {
        var open = Context("Alterar o endpoint de pedidos", "Alterar o endpoint de pedidos para aceitar o canal de venda, conforme o documento de contrato anexado.",
            "Dado o pedido, quando enviar o canal, então ele é gravado.", blockers: [new ReadinessBlocker("APP-3", "Contrato do canal", "In Progress", false, true)]);
        var done = open with { Ticket = open.Ticket with { Blockers = [new ReadinessBlocker("APP-3", "Contrato do canal", "Done", true, true)] } };

        var asking = ReadinessEvaluator.Evaluate(open, [], 1);
        var quiet = ReadinessEvaluator.Evaluate(done, [], 1);

        var dependency = Assert.Single(asking.Questions, question => question.Rule == "external_dependency_open");
        Assert.Contains("APP-3", dependency.Text);
        Assert.Equal("link", dependency.Evidence!.Source);
        Assert.DoesNotContain(quiet.Questions, question => question.Rule == "external_dependency_open");
    }

    [Fact]
    public void Dependencia_que_nao_esta_entre_os_sincronizados_tem_estado_sem_dado()
    {
        var context = Context("Alterar o endpoint de pedidos", "Alterar o endpoint de pedidos para aceitar o canal de venda, conforme o documento de contrato anexado.",
            "Dado o pedido, quando enviar o canal, então ele é gravado.", blockers: [new ReadinessBlocker("OUT-9", null, null, false, false)]);

        var evaluation = ReadinessEvaluator.Evaluate(context, [], 1);

        var dependency = Assert.Single(evaluation.Questions, question => question.Rule == "external_dependency_open");
        Assert.Contains("Sem dado", dependency.Evidence!.Excerpt);
    }

    [Fact]
    public void Regra_de_negocio_com_fonte_no_ticket_nao_pergunta_e_sem_fonte_pergunta()
    {
        var without = Context("Alterar o cálculo do desconto", "Alterar o cálculo do desconto progressivo para pedidos grandes na tela de checkout.",
            "Dado um pedido grande, quando fechar, então o desconto é aplicado.");
        var with = Context("Alterar o cálculo do desconto", "Alterar o cálculo do desconto progressivo conforme a política comercial de março, para pedidos grandes.",
            "Dado um pedido grande, quando fechar, então o desconto é aplicado.");

        Assert.Contains(ReadinessEvaluator.Evaluate(without, [], 1).Questions, question => question.Rule == "business_rule_without_source" && question.Blocking);
        Assert.DoesNotContain(ReadinessEvaluator.Evaluate(with, [], 1).Questions, question => question.Rule == "business_rule_without_source");
    }

    [Fact]
    public void Pergunta_vem_com_o_trecho_do_ticket_que_a_motivou_como_evidencia()
    {
        var evaluation = ReadinessEvaluator.Evaluate(Risky(), [], 1);

        var contract = Question(evaluation, "contract_unspecified");
        Assert.NotNull(contract.Evidence);
        Assert.Equal("ticket", contract.Evidence!.Source);
        Assert.Contains("endpoint", contract.Evidence.Excerpt, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void O_vocabulario_do_motor_nao_usa_travessao()
    {
        var evaluation = ReadinessEvaluator.Evaluate(Risky(), [], 1);

        var text = string.Join(' ', evaluation.Questions.SelectMany(question => new[] { question.Text, question.Why }).Concat(evaluation.Impact.Notes));
        Assert.DoesNotContain('\u2014', text);
        Assert.DoesNotContain('\u2013', text);
    }
}
