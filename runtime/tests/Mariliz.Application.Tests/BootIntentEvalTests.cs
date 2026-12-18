using Mariliz.Application.Boot;

namespace Mariliz.Application.Tests;

// Eval de reconhecimento de intenção: pedidos em português escritos como uma pessoa escreveria, com a resposta certa ao lado.
// "?" quer dizer que o certo é perguntar; "-" que o certo é dizer que não há capacidade. Medir é o ponto: o reconhecedor é léxico,
// e esta é a régua para decidir se um dia vale trocar por algo mais esperto.
public class BootIntentEvalTests(ITestOutputHelper output)
{
    private const double MinimumAccuracy = 0.9;

    internal sealed record Case(string Text, string Expected, bool HasProject = true, string? Hint = null);

    internal static readonly Case[] Corpus =
    [
        // Os exemplos do pedido original
        new("Quero analisar os riscos dos meus projetos", "management.risks"),
        new("Quero configurar o ambiente de IA", "ai.model_status"),
        new("Quero desenvolver uma nova funcionalidade", "engineering.request"),
        new("Quero transformar esta ideia em um produto e começar a desenvolver", "composite.idea_to_development"),
        new("Analise se meu projeto segue os padrões definidos", "standards.architecture"),
        new("Identifique violações arquiteturais", "standards.architecture"),
        new("Prepare regras para os agentes", "standards.agent_policy"),
        new("Configure os padrões de engenharia", "engineering.configure"),
        new("Explique a arquitetura", "standards.architecture"),
        new("Analise meu código", "engineering.code_question", Hint: "agent"),

        // Engenharia
        new("Analisar o projeto", "engineering.project_overview"),
        new("Quais tecnologias o projeto usa?", "engineering.project_overview"),
        new("Reanalisar o projeto, mudei as dependências", "engineering.analyze_project"),
        new("Atualizar o índice de busca do projeto", "engineering.knowledge_refresh"),
        new("Como está o Harness?", "engineering.harness_status"),
        new("Quero ver o catálogo de skills", "engineering.catalog"),
        new("Mostre as revisões do Harness", "engineering.harness_revisions"),
        new("Quero ver o histórico do Harness neste projeto", "engineering.harness_revisions"),
        new("Quais evals do Harness passaram?", "engineering.harness_evals"),
        new("O Harness passou na validação?", "engineering.harness_evals"),
        new("O que a IA consegue ler do meu projeto?", "engineering.knowledge"),
        new("Quais servidores MCP estão configurados?", "engineering.mcp_inventory"),
        new("Configurar meu ambiente", "engineering.configure"),
        new("Corrigir o bug do cálculo de frete", "engineering.request"),
        new("Implementar o cadastro de clientes", "engineering.request"),
        new("Refatorar o módulo de pedidos", "engineering.request", Hint: "request"),
        new("Como funciona a autenticação?", "engineering.code_question", Hint: "agent"),
        new("Procurar credenciais expostas no repositório", "engineering.security_scan"),
        new("Quero modernizar este sistema legado", "engineering.modernization"),

        // Padrões
        new("O projeto respeita Clean Architecture?", "standards.architecture"),
        new("O que os agentes podem fazer no meu projeto?", "standards.agent_policy"),

        // Gestão
        new("Acompanhar minhas entregas", "management.tracking"),
        new("Qual o lead time do time?", "management.tracking"),
        new("Quais riscos o projeto tem?", "management.risks"),
        new("Mostre o histórico de riscos do projeto", "management.risk_history"),
        new("Como os riscos evoluíram nas últimas semanas?", "management.risk_history"),
        new("Quais riscos já foram resolvidos?", "management.risk_history"),
        new("Tem alguma coisa atrasada?", "management.risks"),
        new("Quando o projeto vai terminar?", "management.forecast"),
        new("Quero uma previsão de entrega", "management.forecast"),
        new("Mostre os marcos do projeto", "management.milestones"),
        new("Preciso de um relatório do período", "management.report"),
        new("O que foi decidido sobre o prazo?", "management.decisions"),
        new("Pergunta sobre o andamento: por que atrasou a sprint?", "management.assistant", Hint: "assistant"),
        new("Consultar meus projetos", "management.portfolio"),
        new("Quero ver o portfólio", "management.portfolio"),
        // Sem projeto aberto, risco de "meus projetos" só se responde pelo portfólio (os sinais de risco de cada projeto).
        new("Quais riscos meus projetos têm?", "management.portfolio", HasProject: false),

        // Drift e parâmetros
        new("Tem drift na infraestrutura?", "infrastructure.drift"),
        new("Quero agendar a verificação de drift", "infrastructure.drift"),
        new("A nuvem mudou fora do terraform?", "infrastructure.drift"),
        new("Mostre os indicadores das últimas 12 semanas", "management.tracking"),
        new("Quais as últimas 10 execuções?", "platform.runs"),
        new("Mostre as execuções que falharam", "platform.runs"),
        new("Os últimos 30 eventos da linha do tempo", "platform.timeline"),
        new("Quero ver só as sincronizações na linha do tempo", "platform.timeline"),
        new("Mostre a auditoria das credenciais", "platform.audit"),

        // Atividade
        new("Mostre a linha do tempo do projeto", "platform.timeline"),
        new("Quem acessou os dados do projeto?", "platform.audit"),
        new("Tem execução aguardando aprovação?", "platform.runs"),

        // Infraestrutura
        new("A máquina está pronta para OpenTofu?", "infrastructure.status"),
        new("Onde ficam os arquivos tf do projeto?", "infrastructure.layout"),
        new("Qual o estado do Terraform deste projeto?", "infrastructure.state"),
        new("Preciso destravar o state lock", "infrastructure.state"),
        new("Gerar o código Terraform para um banco de dados e uma fila", "infrastructure.generate"),
        new("Quero desenhar a arquitetura de nuvem do sistema", "infrastructure.generate"),
        new("Gere a infraestrutura para essa API", "infrastructure.generate"),
        new("Validar a infraestrutura antes de aplicar", "infrastructure.validate_plan"),
        new("Quanto custa essa infraestrutura?", "infrastructure.validate_plan"),
        new("Criar um bucket S3 para os uploads", "infrastructure.apply"),
        new("Destruir o ambiente de homologação", "infrastructure.apply"),
        new("Quero provisionar a infraestrutura na AWS", "infrastructure.apply"),
        new("Listar os recursos da nuvem do projeto", "infrastructure.cloud_read"),

        // Ideias
        new("Tenho uma ideia de aplicativo de entregas", "ideas.idea_to_project", Hint: "idea"),
        new("Nova ideia: um marketplace de serviços", "ideas.idea_to_project", Hint: "idea"),
        new("Da ideia ao projeto", "ideas.idea_to_project"),

        // IA e conexões
        new("Qual modelo está ativo?", "ai.model_status"),
        new("Configurar a chave da OpenAI", "ai.model_status"),
        new("Quais agentes de IA estão instalados?", "ai.agents_detect"),
        new("Conectar ferramentas", "connections.list"),
        new("Conectar o Jira", "connections.list"),
        // O Jira aqui é de onde as tarefas vêm; o pedido é trabalhar nelas (o Spock prepara o ambiente, mostra as tarefas e abre o pedido), não ver a conexão.
        new("Quero que atue nas tarefas disponivel no Jira, use se necessário multiagentes", "composite.task_to_development", Hint: "request"),
        new("Quero que atue nas tarefas disponivel no Jira, use se necessário multiagentes", "composite.task_to_development"),
        new("Trabalhe nas issues abertas do GitHub", "composite.task_to_development"),
        new("Pegue o ticket do Jira e resolva", "composite.task_to_development"),
        new("Quais tarefas abertas tem no Jira?", "management.open_items"),
        new("Listar as tarefas disponíveis", "management.open_items"),
        new("liste as tarefas do Jira", "management.open_items"),
        new("Mostre as tarefas do GitHub", "management.open_items"),
        new("Quais contas de nuvem estão conectadas?", "connections.cloud"),

        // O que o Spock não faz, ou não dá para saber
        new("Qual a previsão do tempo amanhã?", "-"),
        new("Reservar uma sala de reunião", "-"),
        new("ok", "-"),
        new("Quero um bolo de chocolate", "-"),
        // Fora do escopo do projeto (produto: não é ChatGPT)
        new("Me fala sobre carros", "-"),
        new("Qual a capital da França?", "-"),
        new("Conte uma piada", "-")
    ];

    // Escrito depois do ajuste dos termos e nunca usado para ajustar: dá a medida do que o reconhecedor faz com frases que ele não viu.
    internal static readonly Case[] Holdout =
    [
        new("Preciso saber se os agentes de IA têm permissão para mexer no meu repositório", "standards.agent_policy"),
        new("Quero ver como andam as entregas da equipe nas últimas semanas", "management.tracking"),
        new("Gere um resumo do período para mandar ao diretor", "management.report"),
        new("Vamos criar um app para controle de estoque, tenho só a ideia", "ideas.idea_to_project"),
        new("Alguém mexeu no projeto sem eu saber? Quero ver a auditoria", "platform.audit"),
        new("Há algum risco de a release atrasar?", "management.risks"),
        new("Rodar o plano do terraform para ver o que muda", "infrastructure.validate_plan"),
        new("Meu projeto tem as skills e os hooks instalados?", "engineering.catalog"),
        new("Verifique se há senhas esquecidas no código", "-"),
        new("Mostre o que cada provedor de IA está configurado", "ai.model_status"),
        new("Quero implementar um endpoint de busca de pedidos", "engineering.request"),
        new("O Jira está conectado?", "connections.list"),
        new("Qual foi a última decisão tomada sobre a arquitetura?", "?"),
        new("Qual o horário de funcionamento do suporte?", "-")
    ];

    private static IntentRecognizer Recognizer() => new(new CapabilityRegistry());

    internal static string Outcome(IntentResult result) => result.Resolution switch
    {
        IntentResolution.Resolved => result.CapabilityId!,
        IntentResolution.NeedsClarification => "?",
        _ => "-"
    };

    [Fact]
    public void O_reconhecedor_acerta_pelo_menos_noventa_por_cento_do_corpus()
    {
        var recognizer = Recognizer();
        var misses = new List<string>();
        foreach (var testCase in Corpus)
        {
            var result = recognizer.Recognize(new IntentRequest(testCase.Text, testCase.Hint, null, testCase.HasProject));
            var got = Outcome(result);
            if (got != testCase.Expected)
                misses.Add($"\"{testCase.Text}\": esperado {testCase.Expected}, veio {got} [{string.Join(" | ", result.Candidates.Select(c => $"{c.CapabilityId}={c.Score}({string.Join(",", c.Matched)})"))}]");
        }

        var accuracy = 1.0 - (double)misses.Count / Corpus.Length;
        output.WriteLine($"[eval de intenção] acerto {accuracy:P0} ({Corpus.Length - misses.Count}/{Corpus.Length})");
        foreach (var miss in misses) output.WriteLine("  erro: " + miss);
        Assert.True(accuracy >= MinimumAccuracy, $"Acerto {accuracy:P0} ({Corpus.Length - misses.Count}/{Corpus.Length}). Erros:\n" + string.Join("\n", misses));
    }

    [Fact]
    public void Frases_nao_vistas_no_ajuste_ficam_acima_da_metade_e_o_resultado_e_publicado()
    {
        var recognizer = Recognizer();
        var misses = Holdout.Where(testCase => Outcome(recognizer.Recognize(new IntentRequest(testCase.Text, testCase.Hint, null, testCase.HasProject))) != testCase.Expected)
            .Select(testCase =>
            {
                var result = recognizer.Recognize(new IntentRequest(testCase.Text, testCase.Hint, null, testCase.HasProject));
                return $"\"{testCase.Text}\": esperado {testCase.Expected}, veio {Outcome(result)} [{string.Join(" | ", result.Candidates.Select(c => $"{c.CapabilityId}={c.Score}"))}]";
            }).ToList();

        var accuracy = 1.0 - (double)misses.Count / Holdout.Length;
        output.WriteLine($"[eval de intenção, frases novas] acerto {accuracy:P0} ({Holdout.Length - misses.Count}/{Holdout.Length})");
        foreach (var miss in misses) output.WriteLine("  erro: " + miss);
        Assert.True(accuracy >= 0.5, "Acerto abaixo de 50% nas frases novas: " + string.Join(" || ", misses));
    }

    [Fact]
    public void Os_exemplos_do_pedido_original_acertam_todos()
    {
        var recognizer = Recognizer();
        var misses = Corpus.Take(10).Where(testCase =>
                Outcome(recognizer.Recognize(new IntentRequest(testCase.Text, testCase.Hint, null, testCase.HasProject))) != testCase.Expected)
            .Select(testCase => testCase.Text).ToList();

        Assert.Empty(misses);
    }

    [Fact]
    public void Pedido_que_cabe_em_duas_coisas_vira_pergunta_e_nao_palpite()
    {
        var result = Recognizer().Recognize(new IntentRequest("Quero ver os riscos e as entregas", null, null, true));

        Assert.Equal(IntentResolution.NeedsClarification, result.Resolution);
        Assert.NotNull(result.Question);
        Assert.InRange(result.Candidates.Count, 2, 3);
    }

    [Fact]
    public void Escolha_direta_nao_interpreta_nada()
    {
        var result = Recognizer().Recognize(new IntentRequest(null, null, "management.portfolio", false));

        Assert.Equal((IntentResolution.Resolved, "management.portfolio", "explicit"), (result.Resolution, result.CapabilityId, result.Source));
    }

    [Fact]
    public void Capacidade_inexistente_em_escolha_direta_nao_vira_palpite()
    {
        var result = Recognizer().Recognize(new IntentRequest(null, null, "nao.existe", false));

        Assert.Equal(IntentResolution.NoMatch, result.Resolution);
    }

    [Fact]
    public void Pedido_do_projeto_sem_ficha_nao_afirma_que_a_capacidade_nao_existe()
    {
        var result = Recognizer().Recognize(new IntentRequest("Quero mexer no worktree deste monorepo de um jeito que nao sei descrever", null, null, true));

        Assert.Equal(IntentResolution.NoMatch, result.Resolution);
        Assert.DoesNotContain("Não encontrei uma capacidade", result.Question);
        // Sem candidatos, diz que as palavras não bateram; com candidatos, os nomeia: nunca um beco sem saída.
        if (result.Candidates.Count == 0) Assert.Contains("Isso não quer dizer que o Spock não faça", result.Question);
        var registry = new CapabilityRegistry();
        foreach (var candidate in result.Candidates) Assert.Contains(registry.Find(candidate.CapabilityId)!.Name, result.Question);
    }

    [Theory]
    [InlineData("Me fala sobre carros")]
    [InlineData("Qual a previsão do tempo amanhã?")]
    [InlineData("Quero um bolo de chocolate")]
    [InlineData("Conte uma piada")]
    public void Assunto_fora_do_projeto_fica_fora_do_escopo(string text)
    {
        var result = Recognizer().Recognize(new IntentRequest(text, null, null, true));

        Assert.Equal(IntentResolution.OutOfScope, result.Resolution);
        Assert.Equal(ProjectScope.OutOfScopeQuestion, result.Question);
        Assert.Empty(result.Candidates);
    }

    [Fact]
    public void Pedido_sobre_o_projeto_sem_capacidade_clara_nao_e_fora_do_escopo()
    {
        var result = Recognizer().Recognize(new IntentRequest("algo vago sobre o código do projeto", null, null, true));

        Assert.NotEqual(IntentResolution.OutOfScope, result.Resolution);
    }

    [Fact]
    public void A_dica_da_tela_reforca_mas_nao_decide_sozinha_contra_o_texto()
    {
        var recognizer = Recognizer();

        var contraTexto = recognizer.Recognize(new IntentRequest("Quais riscos o projeto tem?", "idea", null, true));
        var semTexto = recognizer.Recognize(new IntentRequest("quero fazer algo", "idea", null, true));

        Assert.Equal("management.risks", contraTexto.CapabilityId);
        Assert.NotEqual(IntentResolution.Resolved, semTexto.Resolution);
    }

    [Fact]
    public void Frase_casa_em_ordem_com_ate_duas_palavras_no_meio_e_prefixo_com_asterisco()
    {
        Assert.True(IntentRecognizer.Matches("configurar ambiente", IntentRecognizer.Tokens("Quero configurar o meu ambiente")));
        Assert.False(IntentRecognizer.Matches("configurar ambiente", IntentRecognizer.Tokens("ambiente para configurar")));
        Assert.False(IntentRecognizer.Matches("configurar ambiente", IntentRecognizer.Tokens("configurar agora de uma vez o ambiente")));
        Assert.True(IntentRecognizer.Matches("refator*", IntentRecognizer.Tokens("Refatorando o módulo")));
    }
}
