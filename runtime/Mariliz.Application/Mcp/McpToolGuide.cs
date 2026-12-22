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
            "o contexto de abertura do projeto. Passe `focus` com o assunto da tarefa; ao implementar, `intent` `development` (há também `architecture`, para decidir estrutura com o mapa de módulos, fronteiras e ciclos, `delivery`, `investigation`, `management` e `infrastructure`). Numa sessão longa, chame de novo antes de planejar uma mudança."),
        new("spock_project_briefing", McpGuideTier.Core, "antes de planejar uma mudança: o que o projeto é e por onde começar."),
        new("spock_search_project", McpGuideTier.Core,
            "para achar código, documentos e decisões de um assunto. A busca confere o índice sozinha; se a resposta disser que o índice está atrás do git, chame `spock_boot` com `capabilityId` `engineering.knowledge_refresh`."),
        new("spock_decisions", McpGuideTier.Core, "as decisões registradas do projeto, antes de mudar algo que elas cobrem."),
        new("spock_boot", McpGuideTier.Core,
            "no início de uma tarefa de mudança, correção ou investigação: passe o pedido em `request` e siga o `brief` (tipo, risco, restrições e o plano mínimo). Serve também para o estado do Harness, o que o Spock sabe fazer, e para atualizar o índice (`capabilityId` `engineering.knowledge_refresh`, só pasta de dados). O que alteraria o repositório continua sendo a tela do aplicativo."),
        new("spock_version_check", McpGuideTier.Core,
            "antes de concluir uma tarefa que mexeu em código ou configuração: aponta versão trocada sem pedido e combinação incompatível."),
        new("spock_review_changes", McpGuideTier.Core,
            "antes de encerrar um turno em que você alterou arquivo: revisa as alterações não commitadas com juízes determinísticos, sem modelo; com a pasta limpa, revisa os commits da branch contra a base (`base` escolhe outra). Vale antes ou depois do commit. Se `rejected`, corrija e chame de novo. Traz `impact`: quem depende do que você alterou e ficou fora da alteração, quais o mapa não liga a um teste e os pontos cegos; confira os sem teste, que isso não muda o veredito."),
        new("spock_git_changes", McpGuideTier.Core, "antes de dar a tarefa por pronta: o que mudou no git (branch, commits, arquivos, worktrees; nunca o conteúdo)."),
        new("spock_delivery_check", McpGuideTier.Core,
            "se a tarefa veio de um item de trabalho, confira a entrega (`item`, ou `story` quando o pedido cita uma história do backlog). Só lê a revisão já feita; ela vale depois do commit se o conteúdo não mudou. Teste só conta se o Spock o executou (`spock_run_checks`). O `impact` gravado na revisão vem junto, e os dependentes sem teste direto entram no risco residual sem bloquear."),
        new("spock_run_checks", McpGuideTier.Core,
            "para o teste da tarefa contar na entrega (DG-004): `kind` `test` roda o que a pessoa autorizou na tela Qualidade, e é o Spock quem executa. Sem autorização ele diz o que a pessoa deve fazer; não informe resultado."),
        new("spock_pull_request_status", McpGuideTier.Core, "se há pull request: o estado dele que o Spock já sincronizou (arquivos, revisões, checks)."),
        new("spock_knowledge_propose", McpGuideTier.Core,
            "quando você descobrir algo do projeto que vale guardar: sugere um conhecimento, que fica como candidato até a pessoa aprovar na tela do Spock e não entra em contexto nenhum antes disso. Não toca na tarefa do ciclo nem no projeto."),
        new("spock_impact", McpGuideTier.Core,
            "antes de mudar ou apagar um arquivo ou um nome de código (`target`): quem depende dele no mapa estrutural do projeto (cérebro), com a linha, os testes e onde ele é declarado. Com `depth` (até 6) segue as dependências indiretas e diz a força de cada uma; `include` aceita `tests` e `attention`. Diz o que o mapa não cobre."),

        new("spock_task_status", McpGuideTier.Situational,
            "quando o pedido traz o id da tarefa do ciclo (tsk-...): em que passo ela está, o que falta, o que cada passo exige e quais você registra. Só lê."),
        new("spock_task_register", McpGuideTier.Situational,
            "ao terminar um passo seu na tarefa do ciclo (viabilidade, plano técnico, mudança, testes, pull request): registra o tipo, o hash e a referência do que produziu, como declarado por você. Não aprova nem pula nada: a pessoa decide na tela."),
        new("spock_task_progress", McpGuideTier.Situational,
            "quando você implementa uma tarefa do Spock (o pedido traz a branch spock/...): avise o andamento com uma frase curta, sem segredo: phase=started ao começar, progress nos marcos, done ao terminar (com o PR) e failed ou blocked se não deu. É o que faz a tela mostrar que você trabalha."),
        new("spock_list_projects", McpGuideTier.Situational, "quais projetos o Spock tem abertos e o id de cada um, para usar em `project`."),
        new("spock_prompt_brief", McpGuideTier.Situational, "pedido vago: organiza evidências do índice sem alterar o texto original."),
        new("spock_architecture_reference", McpGuideTier.Situational, "padrões de engenharia da Organização (quando usar e quando evitar), por id REF-, por tecnologia ou pelas stacks do projeto."),
        new("spock_brain_critical", McpGuideTier.Situational,
            "ao priorizar uma revisão: os arquivos que pedem atenção primeiro, com faixa e sinais. Ordem de revisão, não previsão de defeito; `scope` limita a um módulo."),
        new("spock_brain_debt", McpGuideTier.Situational,
            "a dívida técnica por regra (ciclo, violação, sem teste, tamanho, complexidade), com arquivo e motivo; sem nota única."),
        new("spock_architecture_state", McpGuideTier.Situational, "a arquitetura como o Spock a vê agora: achados da análise e a avaliação gravada, com as divergências."),
        new("spock_harness_evals", McpGuideTier.Situational, "o resultado dos evals da última aplicação ou validação do Harness; não roda nenhum."),
        new("spock_review_history", McpGuideTier.Situational, "as últimas revisões do projeto: veredito, achados e o resultado de cada juiz; não roda revisão."),
        new("spock_assessment_history", McpGuideTier.Situational, "as avaliações do sistema em execução (E2E): veredito, taxa de aprovação e totais da última execução; não executa nada."),
        new("spock_security_scan", McpGuideTier.Situational, "a varredura de segurança do projeto: achados com arquivo e linha, nunca o valor de uma credencial."),
        new("spock_harness_rules", McpGuideTier.Situational, "as regras que valem no projeto: o estado do Harness por componente e a política que o hook faz cumprir."),
        new("spock_context_deliveries", McpGuideTier.Situational, "com base em quê o Spock respondeu: as últimas entregas de contexto, sem o texto entregue."),
        new("spock_work_item_context", McpGuideTier.Situational,
            "a descrição, os metadados e o ticket inteiro (comentários, subtarefas, vínculos, anexos) de uma tarefa do Jira ou do GitHub pelo id (só o que a política do projeto libera para a IDE)."),
        new("spock_work_items", McpGuideTier.Situational,
            "quando a pessoa pede a lista das tarefas abertas (mine para só as dela): id, título, situação e endereço do que já foi sincronizado. Para a descrição de uma delas, spock_work_item_context."),
        new("spock_design_theme_read", McpGuideTier.Situational, "a identidade visual de um projeto de referência já autorizado, como theme.css."),
        new("spock_cloud_connections", McpGuideTier.Situational,
            "quando o projeto liberou conexões cloud para agentes: quais existem. Depois delas, as ferramentas aws_*, azure_* e gcp_* leem a infraestrutura, também só leitura."),
        new("spock_iac_status", McpGuideTier.Situational, "se o OpenTofu ou o Terraform está disponível e o que os arquivos .tf exigem."),
        new("spock_iac_plan_summary", McpGuideTier.Situational, "o último plano de infraestrutura que a pessoa gerou: o que seria criado, alterado ou destruído."),
        new("spock_iac_history", McpGuideTier.Situational, "as operações de infraestrutura do projeto, da mais recente para a mais antiga."),
        new("spock_iac_drift_summary", McpGuideTier.Situational, "a última verificação de drift que a pessoa rodou."),
        new("spock_iac_state", McpGuideTier.Situational, "onde vive o state de cada raiz e os riscos dele; não abre o state."),
        new("spock_iac_blueprint_check", McpGuideTier.Situational, "confere um desenho de infraestrutura com as checagens da tela Infraestrutura; não grava nada."),
        new("spock_iac_validate", McpGuideTier.Situational, "roda fmt -check e validate sobre uma cópia da configuração; deixa uma operação no histórico e não toca a nuvem."),

        new("spock_architecture_assessment_prepare", McpGuideTier.Journey, "avaliação de arquitetura: a análise do código e o formato para você gravar a avaliação."),
        new("spock_architecture_assessment_check", McpGuideTier.Journey, "avaliação de arquitetura: confere o que você gravou."),
        new("spock_assessment_plan_prepare", McpGuideTier.Journey, "plano de testes de ponta a ponta: o vocabulário de passos e onde gravar."),
        new("spock_assessment_plan_check", McpGuideTier.Journey, "plano de testes de ponta a ponta: confere o que você gravou; a pessoa aprova no Spock."),
        new("spock_modernization_plan_prepare", McpGuideTier.Journey, "plano de modernização: divergências, versões desatualizadas e o formato do plano."),
        new("spock_modernization_plan_check", McpGuideTier.Journey, "plano de modernização: confere o plano e diz quais passos a pessoa aprovou."),
        new("spock_project_design_prepare", McpGuideTier.Journey, "da ideia ao projeto: o formato de especificação, arquitetura e backlog."),
        new("spock_project_design_check", McpGuideTier.Journey, "da ideia ao projeto: confere o que você gravou."),
        new("spock_project_scaffold_prepare", McpGuideTier.Journey, "criação do projeto: versões escolhidas, comandos oficiais e a verificação."),
        new("spock_project_scaffold_check", McpGuideTier.Journey, "criação do projeto: confere o que você criou contra o plano."),
        new("spock_iac_architecture_prepare", McpGuideTier.Journey, "desenho de infraestrutura: regras e formato para você propor, conferir e gravar a proposta.")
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
            .Append("Para o estado do Harness e o que o Spock sabe fazer, use spock_boot.\n\nO que chamar, e quando:\n");
        foreach (var entry in Of(McpGuideTier.Core)) text.Append("- ").Append(entry.Name).Append(": ").Append(entry.When).Append('\n');
        text.Append("\nQuando a tarefa pedir o assunto:\n");
        foreach (var entry in Of(McpGuideTier.Situational)) text.Append("- ").Append(entry.Name).Append(": ").Append(entry.When).Append('\n');
        text.Append("\nNas jornadas que o aplicativo conduz, cada passo tem um par: *_prepare entrega o formato e *_check confere o que você gravou. Só leitura.\n");
        foreach (var entry in Of(McpGuideTier.Journey)) text.Append("- ").Append(entry.Name).Append(": ").Append(entry.When).Append('\n');
        return text.ToString().TrimEnd();
    }
}
