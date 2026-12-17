using Mariliz.Application.Integrations;

namespace Mariliz.Application.Preflight;

internal sealed record PreflightExplanation(string Message, string? Fix, string? Target);

// Todo texto da pré-checagem sai daqui: o que o provedor escreveu (mensagem de erro, nome de arquivo, endereço) nunca é repetido.
internal static class PreflightText
{
    public const string Connections = "connections";
    public const string Agents = "agents";
    public const string Models = "models";
    public const string Harness = "harness";

    public static PreflightExplanation Explain(string capability, string code)
    {
        var git = capability.StartsWith("git.", StringComparison.Ordinal);
        var writes = capability is PreflightCapabilities.GitPush or PreflightCapabilities.GitOpenPullRequest;
        return code switch
        {
            PreflightReasons.CredentialRejected when capability.StartsWith("model.", StringComparison.Ordinal) => new(
                "O provedor de IA desta etapa recusou a chave no último teste.",
                "Crie outra chave no site do provedor e salve em Conexões › Modelos.", Models),
            PreflightReasons.CredentialRejected => new(
                "O provedor recusou a credencial: o token foi revogado, venceu ou não tem os escopos certos.",
                "Atualize a credencial da conexão em Serviços.", Connections),
            PreflightReasons.PermissionDenied when writes => new(
                "A sua conta só tem leitura neste repositório.",
                "Peça permissão de escrita no repositório, ou use uma conta que a tenha.", Connections),
            PreflightReasons.PermissionDenied when git => new(
                "A credencial não tem permissão para ler este repositório.",
                "Dê acesso ao repositório ao token (ou use outra conta) e confira de novo.", Connections),
            PreflightReasons.PermissionDenied => new(
                "A credencial não tem permissão para esta leitura no Jira.",
                "Dê ao token os escopos read:jira-work e read:jira-user (ou use a conta que alcança o projeto).", Connections),
            PreflightReasons.SsoRequired => new(
                "A organização dona do repositório exige autorizar o token por SSO.",
                "No GitHub, autorize o token para a organização (Configure SSO) e confira de novo.", Connections),
            PreflightReasons.NotFound when capability == PreflightCapabilities.GitRepositoryAccess => new(
                "O repositório não existe ou o token não o enxerga (o GitHub responde igual nos dois casos).",
                "Confira o repositório vinculado ao projeto e se o token tem acesso a ele.", Connections),
            PreflightReasons.NotFound when capability == PreflightCapabilities.JiraReadAttachments => new(
                "O anexo usado como amostra já não existe, então o download não foi testado.",
                "Confira de novo com a tarefa que vai ser executada.", null),
            PreflightReasons.NotFound => new(
                "O provedor não encontrou o recurso, ou a credencial não o alcança.",
                "Confira o projeto vinculado e a chave da tarefa.", Connections),
            PreflightReasons.RateLimited => new(
                "O provedor limitou as chamadas desta credencial agora.",
                "Confira de novo em alguns minutos.", null),
            PreflightReasons.ProviderUnavailable => new(
                "O provedor não respondeu (rede ou instabilidade).",
                "Confira a conexão com a internet e tente de novo.", null),
            PreflightReasons.InvalidResponse => new(
                "O provedor respondeu de um jeito que o Spock não entendeu.",
                "Tente de novo; se persistir, teste a conexão em Serviços.", Connections),
            PreflightReasons.Timeout => new(
                "A conferência passou do tempo máximo e foi interrompida.",
                "Tente de novo.", null),
            PreflightReasons.Incomplete => new(
                "A conferência não terminou dentro do orçamento de tempo.",
                "Tente de novo.", null),
            PreflightReasons.ScopeMissing => new(
                "O token clássico não tem o escopo «repo», necessário para criar branch e abrir PR.",
                "Crie um token com o escopo repo (ou entre no gh com ele) e atualize a conexão em Serviços.", Connections),
            PreflightReasons.TokenUnscoped => new(
                "Token de acesso refinado: o GitHub não diz o que ele pode escrever. A sua conta pode escrever no repositório, mas se o token tem as permissões «Contents» e «Pull requests» de escrita só se vê ao usar.",
                "Se o agente falhar ao enviar ou abrir o PR, confira as permissões do token em Serviços.", Connections),
            PreflightReasons.PermissionsNotReported => new(
                "O GitHub não informou as permissões da sua conta neste repositório.",
                "Confira no GitHub se você pode escrever no repositório.", null),
            PreflightReasons.Archived => new(
                "O repositório está arquivado: não aceita branches nem pull requests.",
                "Desarquive o repositório ou vincule outro ao projeto.", Connections),
            PreflightReasons.NoSample => new(
                "Não havia item de amostra para provar isto (o projeto está sem itens ou nenhum tem anexo).",
                "Confira com a tarefa que vai ser executada: ela entra como amostra quando a chave é informada.", null),
            PreflightReasons.NotSupported when capability == PreflightCapabilities.JiraReadAttachments => new(
                "Este acesso (entrar com a conta Atlassian) não entrega o conteúdo dos anexos: o agente verá só os nomes.",
                "Para o agente ler os anexos, reconecte o Jira com um token de API.", Connections),
            PreflightReasons.NotSupported => new(
                "Este acesso não trouxe isto na leitura de teste.",
                "Se o agente precisar disto, reconecte o Jira com um token de API.", Connections),
            PreflightReasons.RedirectRefused => new(
                "O Jira mandou baixar o anexo de um endereço que o Spock não aceita; o anexo será listado, mas não baixado.",
                null, null),
            PreflightReasons.NotConnected => new(
                "A conexão está sem credencial ou foi desconectada.",
                "Reconecte ou atualize a credencial em Serviços.", Connections),
            PreflightReasons.NoIntegration when git => new(
                "Este projeto não tem um repositório do GitHub vinculado.",
                "Vincule o repositório ao projeto em Serviços.", Connections),
            PreflightReasons.NoIntegration => new(
                "Este projeto não tem o Jira vinculado.",
                "Vincule o projeto do Jira em Serviços.", Connections),
            PreflightReasons.TasksFromGitHub => new(
                "As tarefas deste projeto vêm do GitHub, não do Jira.", null, null),
            PreflightReasons.IdeLevelTooLow => new(
                "O vínculo com o Jira está no nível «Nada» ou «Números e datas» para as IDEs: o agente recebe contagens, não o item da tarefa.",
                "Em Serviços, suba o nível das IDEs deste vínculo para «Números, dados e descrição de cada item» (o Spock não muda isso sozinho).", Connections),
            PreflightReasons.IdeLevelNeedsFull => new(
                "O vínculo com o Jira entrega à IDE só os dados do item, sem descrição, comentários nem anexos.",
                "Em Serviços, suba o nível das IDEs deste vínculo para «Números, dados e descrição de cada item» (o Spock não muda isso sozinho).", Connections),
            PreflightReasons.CannotVerifyWithoutWriting => new(
                "Aprovar um PR só se prova aprovando de verdade, e o Spock não escreve no GitHub para testar. Quem aprova é sempre uma pessoa, na conta dela.",
                "Se o agente precisar aprovar, confira nas regras da branch quem pode.", null),
            PreflightReasons.NoModel when capability == PreflightCapabilities.ModelJudge => new(
                "Não há modelo configurado para o juiz: a segunda opinião não roda e só a verificação do motor decide.",
                "Configure uma chave de modelo em Conexões › Modelos.", Models),
            PreflightReasons.NoModel => new(
                "Não há modelo configurado: o plano e o impacto vêm só das regras do Spock.",
                "Configure uma chave de modelo em Conexões › Modelos.", Models),
            PreflightReasons.NotPrepared => new(
                "O Spock ainda não foi preparado em nenhum agente neste projeto.",
                "Prepare o agente na tela Agentes.", Agents),
            PreflightReasons.McpNotRegistered => new(
                "Há agente preparado, mas sem o servidor MCP do Spock: só as instruções foram gravadas.",
                "Instale ou atualize o Spock Studio e reaplique o Harness, ou conecte o agente pela tela Agentes.", Agents),
            PreflightReasons.NotInstalled => new(
                "Nenhum agente (Claude Code, Cursor, Codex) foi encontrado neste computador.",
                "Instale um agente e entre com a sua conta.", Agents),
            PreflightReasons.HookMissing => new(
                "O hook de política não está no projeto: nada impede o agente de mesclar um PR.",
                "Aplique o Harness do projeto na tela Configurar.", Harness),
            PreflightReasons.HookModified => new(
                "O hook de política foi alterado ou apagado: a regra de não mesclar pode não valer.",
                "Reaplique o Harness do projeto na tela Configurar.", Harness),
            PreflightReasons.HarnessNotVersioned => new(
                "O Harness que o Spock aplicou (spock.yaml, .mcp.json, hooks) ainda não está commitado na base da tarefa. Ao preparar o ambiente, o Spock o leva para a branch da tarefa, num commit à parte que vai no PR; com a persistência desligada, o ambiente nasce sem ele e o MCP e os hooks do agente não funcionam nele.",
                "Commite o Harness na base (develop, master ou main) para o time inteiro recebê-lo sem depender do PR desta tarefa, ou deixe o Spock levá-lo no PR, num commit à parte.", Harness),
            _ => new(
                "Não foi possível conferir isto agora.",
                "Tente de novo.", null)
        };
    }

    public static readonly string Writes =
        "Só leitura: nenhuma chamada da pré-checagem escreve em um provedor, e nenhuma credencial, endereço assinado ou texto do provedor aparece neste resultado.";

    public static readonly string Deduced =
        "Criar branch, abrir PR e aprovar PR só se provam escrevendo. O Spock deduz pelas permissões que o GitHub informa da credencial (a permissão da conta no repositório e os escopos do token clássico) e diz «não verificado» quando isso não basta.";

    public static readonly string AgentLogin =
        "O agente cria branch e PR com o login dele (gh ou git), que pode ser outra conta que a da conexão do Spock. A conferência vale para a credencial do Spock.";

    public static readonly string SameLogin = "A conexão usa o login do gh deste computador, o mesmo que o agente usa.";

    public static readonly string Partial = "O tempo da pré-checagem acabou antes de tudo ser conferido: o que ficou de fora voltou como não verificado.";
}
