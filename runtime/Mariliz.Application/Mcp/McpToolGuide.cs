using System.Text;

namespace Mariliz.Application.Mcp;

public sealed record McpToolGuideEntry(string Name, McpGuideTier Tier, string When);

/// <summary>
/// A fonte única do que se diz ao agente sobre cada ferramenta do catálogo: quando chamar. O texto do servidor MCP (instructions) e o
/// bloco de CLAUDE.md, AGENTS.md e da regra do Cursor saem daqui, então uma ferramenta nova sem entrada reprova o teste em vez de
/// ficar invisível para o agente.
/// </summary>
public static class McpToolGuide
{
    public static IReadOnlyList<McpToolGuideEntry> Entries { get; } =
    [
        new("spock_context_bootstrap", McpGuideTier.Core,
            "o contexto de abertura do projeto. Passe `focus` com o assunto e `intent`: `development` para implementar, `architecture` para decidir estrutura, ou `delivery`, `investigation`, `management`, `infrastructure`. Chame de novo antes de planejar outra mudança."),
        new("spock_project_briefing", McpGuideTier.Core, "antes de planejar uma mudança: o que o projeto é e por onde começar."),
        new("spock_search_project", McpGuideTier.Core,
            "para achar código, documentos e decisões de um assunto. Se a resposta disser que o índice está atrás do git, chame `spock_boot` com `capabilityId` `engineering.knowledge_refresh`."),
        new("spock_decisions", McpGuideTier.Core, "as decisões registradas do projeto, antes de mudar algo que elas cobrem."),
        new("spock_boot", McpGuideTier.Core,
            "no início de mudança, correção ou investigação: passe o pedido em `request` e siga o `brief`. Também diz o estado do Harness e o que o Spock sabe fazer, e atualiza o índice (só pasta de dados). O que altera o repositório é na tela do aplicativo."),
        new("spock_version_check", McpGuideTier.Core,
            "antes de concluir tarefa que mexeu em código ou configuração: versão trocada sem pedido e combinação incompatível."),
        new("spock_review_changes", McpGuideTier.Core,
            "antes de encerrar um turno com arquivo alterado: juízes determinísticos revisam o não commitado ou, com a pasta limpa, a branch contra `base`. Se `rejected`, corrija e chame de novo. Confira em `impact` os dependentes sem teste; o veredito não muda por eles."),
        new("spock_git_changes", McpGuideTier.Core, "antes de dar a tarefa por pronta: branch, commits, arquivos e worktrees; nunca o conteúdo."),
        new("spock_delivery_check", McpGuideTier.Core,
            "tarefa de um item de trabalho: confira a entrega (`item`, ou `story` do backlog). Só lê a revisão feita. Teste só conta se o Spock o executou (`spock_run_checks`). Dependente sem teste entra no risco residual, sem bloquear."),
        new("spock_run_checks", McpGuideTier.Core,
            "para o teste contar na entrega: `kind` `test` roda o que a pessoa autorizou na tela Qualidade. Sem autorização ele diz o que fazer; não informe resultado."),
        new("spock_pull_request_status", McpGuideTier.Core, "o estado do pull request já sincronizado (arquivos, revisões, checks)."),
        new("spock_knowledge_propose", McpGuideTier.Core,
            "ao descobrir algo que vale guardar: fica candidato até a pessoa aprovar na tela e não entra em contexto antes. Não toca na tarefa nem no projeto."),
        new("spock_impact", McpGuideTier.Core,
            "antes de mudar ou apagar um arquivo ou nome de código (`target`): quem depende, com linha, testes e declaração. `depth` (até 6) segue as indiretas e diz a força; `include` aceita `tests`, `attention`, `entryPoints` (as telas, rotas e endpoints que alcançam cada arquivo) e `capabilities`. Diz o que não cobre."),

        new("spock_task_status", McpGuideTier.Situational,
            "pedido com id de tarefa (tsk-...): passo atual, o que falta e o que você registra. Só lê."),
        new("spock_task_register", McpGuideTier.Situational,
            "ao terminar um passo seu na tarefa: registra tipo, hash e referência, como declarado por você. Não aprova nem pula nada."),
        new("spock_task_progress", McpGuideTier.Situational,
            "tarefa do Spock (branch spock/...): frase curta sem segredo, phase=started, progress, done (com o PR), failed ou blocked."),
        new("spock_list_projects", McpGuideTier.Situational, "os projetos abertos e o id de cada um, para `project`."),
        new("spock_prompt_brief", McpGuideTier.Situational, "pedido vago: evidências do índice sem alterar o texto."),
        new("spock_architecture_reference", McpGuideTier.Situational, "padrões de engenharia da Organização, por id REF-, tecnologia ou stack."),
        new("spock_brain_critical", McpGuideTier.Situational,
            "o que revisar primeiro, com faixa e sinais; não prevê defeito. `scope` limita a um módulo."),
        new("spock_brain_debt", McpGuideTier.Situational,
            "dívida técnica por regra (ciclo, violação, sem teste, tamanho, complexidade); sem nota única."),
        new("spock_brain_dependencies", McpGuideTier.Situational,
            "o que um arquivo, nome ou módulo (`target`) usa e quem o usa, com trecho e ciclos."),
        new("spock_brain_explain", McpGuideTier.Situational, "como `from` e `to` se ligam: caminhos com trecho."),
        new("spock_brain_overview", McpGuideTier.Situational, "o retrato do projeto ou de um módulo: camadas, pacotes, saúde."),
        new("spock_brain_revision", McpGuideTier.Situational, "a revisão do índice e o que mudou nas relações desde `since`."),
        new("spock_brain_find_rule", McpGuideTier.Situational, "regra de negócio aprovada sobre um assunto (`query`), com âncora; candidata vem marcada."),
        new("spock_brain_knowledge", McpGuideTier.Situational, "conhecimento aprovado e decisões, por `topic`, `anchor` ou `states`."),
        new("spock_brain_parity", McpGuideTier.Situational,
            "modernização: a paridade do par (legado e moderno) por funcionalidade, com estado, evidência a favor e contra, declarações e pendências da pessoa. `not_implemented` é o casamento não achar par, não a falta; nada sai `validated` sem comportamento observado. Só lê: calcular, confirmar e recusar são da pessoa, na tela."),
        new("spock_architecture_state", McpGuideTier.Situational, "achados da análise de arquitetura, a avaliação gravada e as divergências."),
        new("spock_harness_evals", McpGuideTier.Situational, "resultado dos últimos evals do Harness; não roda."),
        new("spock_review_history", McpGuideTier.Situational, "últimas revisões: veredito, achados e juízes; não roda."),
        new("spock_assessment_history", McpGuideTier.Situational, "últimas avaliações E2E: veredito e totais; não executa."),
        new("spock_security_scan", McpGuideTier.Situational, "achados de segurança com arquivo e linha, nunca o valor da credencial."),
        new("spock_harness_rules", McpGuideTier.Situational, "as regras do projeto: estado do Harness e política do hook."),
        new("spock_context_deliveries", McpGuideTier.Situational, "com base em quê o Spock respondeu, sem o texto entregue."),
        new("spock_work_item_context", McpGuideTier.Situational,
            "o ticket inteiro de uma tarefa do Jira ou GitHub pelo id (o que a política libera)."),
        new("spock_work_items", McpGuideTier.Situational,
            "tarefas abertas já sincronizadas (mine: só as da pessoa)."),
        new("spock_design_theme_read", McpGuideTier.Situational, "identidade visual de um projeto de referência autorizado (theme.css)."),
        new("spock_cloud_connections", McpGuideTier.Situational,
            "conexões cloud liberadas; com elas, aws_*, azure_* e gcp_* leem a infraestrutura."),
        new("spock_iac_status", McpGuideTier.Situational, "se OpenTofu ou Terraform está disponível e o que os .tf exigem."),
        new("spock_iac_plan_summary", McpGuideTier.Situational, "o último plano: o que seria criado, alterado ou destruído."),
        new("spock_iac_history", McpGuideTier.Situational, "operações de infraestrutura, da mais recente."),
        new("spock_iac_drift_summary", McpGuideTier.Situational, "a última verificação de drift."),
        new("spock_iac_state", McpGuideTier.Situational, "onde vive cada state e os riscos; não abre o state."),
        new("spock_iac_blueprint_check", McpGuideTier.Situational, "checa um desenho de infraestrutura; não grava."),
        new("spock_iac_validate", McpGuideTier.Situational, "fmt -check e validate numa cópia; não toca a nuvem."),

        new("spock_architecture_assessment_prepare", McpGuideTier.Journey, "avaliação de arquitetura: análise do código e formato."),
        new("spock_architecture_assessment_check", McpGuideTier.Journey, "confere a avaliação que você gravou."),
        new("spock_assessment_plan_prepare", McpGuideTier.Journey, "testes de ponta a ponta: vocabulário de passos e onde gravar."),
        new("spock_assessment_plan_check", McpGuideTier.Journey, "confere o plano de testes; a pessoa aprova no Spock."),
        new("spock_parity_scenarios_prepare", McpGuideTier.Journey, "paridade: cenários de caixa-preta de um par legado e moderno."),
        new("spock_parity_scenarios_check", McpGuideTier.Journey, "confere os cenários de paridade; só a pessoa manda executar."),
        new("spock_modernization_plan_prepare", McpGuideTier.Journey, "modernização: divergências, versões velhas e formato do plano."),
        new("spock_modernization_plan_check", McpGuideTier.Journey, "confere o plano de modernização e diz os passos aprovados."),
        new("spock_project_design_prepare", McpGuideTier.Journey, "da ideia ao projeto: formato de especificação, arquitetura e backlog."),
        new("spock_project_design_check", McpGuideTier.Journey, "da ideia ao projeto: confere o que você gravou."),
        new("spock_project_scaffold_prepare", McpGuideTier.Journey, "criação do projeto: versões, comandos oficiais e verificação."),
        new("spock_project_scaffold_check", McpGuideTier.Journey, "confere o projeto criado contra o plano."),
        new("spock_iac_architecture_prepare", McpGuideTier.Journey, "desenho de infraestrutura: regras e formato para propor e gravar.")
    ];

    private static IEnumerable<McpToolGuideEntry> Of(McpGuideTier tier) => Entries.Where(entry => entry.Tier == tier);

    /// <summary>As ferramentas que o agente chama sem ser mandado, uma por linha, para o bloco dos arquivos da equipe.</summary>
    public static string CoreBullets() => string.Join("\n", Of(McpGuideTier.Core).Select(entry => $"- `{entry.Name}`: {entry.When}"));

    /// <summary>O texto que o servidor MCP entrega a toda IDE no initialize.</summary>
    public static string ServerInstructions()
    {
        var text = new StringBuilder();
        text.Append("Spock Intelligence Gateway: o Spock amplia o agente desta IDE com o cérebro do projeto (perfil, Harness, decisões, ")
            .Append("índice de conhecimento e mapa estrutural). Você raciocina e edita; o Spock contextualiza, governa e valida. ")
            .Append("Só leitura, com exceções: spock_knowledge_propose sugere um conhecimento (candidato até a pessoa aprovar na tela), ")
            .Append("spock_task_register registra o progresso de um passo seu na tarefa do ciclo, spock_task_progress avisa o andamento da tarefa (só ao lado do ambiente dela) ")
            .Append("e spock_run_checks roda no seu ambiente só a verificação que a pessoa autorizou. ")
            .Append("Numa sessão nova, comece por spock_context_bootstrap ou pelo resource spock://project/<projectId>/context (resources/list); ")
            .Append("a IDE deve reler quando chegar notifications/resources/list_changed. Sem 'project', vale o projeto da pasta atual. ")
            .Append("\n\nO que chamar, e quando:\n");
        foreach (var entry in Of(McpGuideTier.Core)) text.Append("- ").Append(entry.Name).Append(": ").Append(entry.When).Append('\n');
        text.Append("\nQuando a tarefa pedir o assunto:\n");
        foreach (var entry in Of(McpGuideTier.Situational)) text.Append("- ").Append(entry.Name).Append(": ").Append(entry.When).Append('\n');
        text.Append("\nNas jornadas que o aplicativo conduz, cada passo tem um par: *_prepare entrega o formato e *_check confere o que você gravou. Só leitura.\n");
        foreach (var entry in Of(McpGuideTier.Journey)) text.Append("- ").Append(entry.Name).Append(": ").Append(entry.When).Append('\n');
        return text.ToString().TrimEnd();
    }
}
