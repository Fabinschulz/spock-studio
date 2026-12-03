import type { MessageTree } from '../types';

export const ptBR: MessageTree = {
  shell: {
    home: 'Início',
    work: 'Trabalho',
    connections: 'Conexões',
    review: 'Revisar',
    more: 'Mais',
    settings: 'Configurações',
    routines: 'Rotinas',
    runs: 'Execuções',
    diagnostics: 'Diagnóstico',
    notifications: 'Notificações',
    about: 'Sobre',
    language: 'Idioma',
    updates: 'Atualizações'
  },
  language: {
    title: 'Idioma',
    description: 'Escolha o idioma da interface neste computador.',
    uiLabel: 'Idioma da interface',
    agentsLabel: 'Idioma das respostas dos agentes',
    agentsHint: 'Separado da interface: mudar o idioma da UI não altera sozinho o idioma das respostas dos agentes.',
    partialNotice: 'A tradução ainda é parcial. Telas sem cobertura continuam em português.',
    saved: 'Preferência de idioma salva.',
    ptBR: 'Português (Brasil)',
    en: 'English'
  },
  routines: {
    title: 'Rotinas',
    description: 'Monte sequências reutilizáveis de leituras do projeto {name}, salve e execute sob demanda.',
    details:
      'Nesta entrega as rotinas só executam capacidades de leitura ou preparação. Alterações no projeto continuam nas telas próprias, com aprovação.',
    keepOpen: 'Com o aplicativo fechado, intervalos e eventos não disparam. A execução manual continua disponível.',
    sectionTemplates: '1. Escolha um modelo',
    sectionEditor: '2. Prepare e salve',
    sectionRun: '3. Execute e acompanhe',
    empty: 'Nenhuma rotina ainda',
    emptyHint: 'Use um modelo acima ou salve a primeira sequência de passos.',
    save: 'Salvar rotina',
    run: 'Executar',
    edit: 'Editar',
    pause: 'Pausar',
    activate: 'Ativar',
    duplicate: 'Duplicar',
    remove: 'Excluir',
    triggerManual: 'Execução manual',
    triggerInterval: 'Intervalo (app aberto)',
    triggerEvent: 'Evento interno (app aberto)'
  },
  notifications: {
    title: 'Notificações',
    description: 'Escolha quais avisos do sistema operacional o Spock Studio pode mostrar neste computador.',
    loading: 'Lendo as preferências…',
    loadError: 'Não foi possível ler as preferências.',
    saved: 'Preferências salvas.',
    saveError: 'Não foi possível salvar as preferências.',
    sectionTitle: 'Avisos do sistema',
    sectionHint: 'Os textos são genéricos de propósito: nada do projeto sai para a central de notificações.',
    approval: 'Aprovação pendente',
    approvalHint: 'Quando uma execução espera a sua decisão e a janela não está à vista.',
    routineFailed: 'Falha de rotina',
    routineFailedHint: 'Quando uma rotina termina com falha.',
    syncFinished: 'Sincronização concluída',
    syncFinishedHint: 'Quando uma sincronização de integração termina com sucesso ou parcialmente.',
    on: 'Ativado',
    off: 'Desativado'
  },
  updates: {
    title: 'Atualizações',
    description:
      'Versão instalada e checagem manual do canal de releases. A instalação automática assinada vem depois.',
    current: 'Versão instalada',
    check: 'Procurar atualização',
    checking: 'Consultando o canal…',
    none: 'Nenhuma release mais nova neste canal.',
    newer: 'Há uma versão mais nova disponível.',
    integrityTitle: 'Integridade',
    integrity:
      'Confira o SHA256SUMS.txt publicado com o instalador antes de substituir a versão atual. Sem assinatura de código ainda não há atualização automática.'
  },
  about: {
    title: 'Sobre',
    description: '{name}: {tagline}.',
    appSection: 'Aplicativo',
    appBody: '{name} v{version}. SPOCK quer dizer {meaning}.',
    noticesTitle: 'Avisos de terceiros',
    noticesDescription:
      'Este aplicativo inclui software de terceiros. Os textos de licença abaixo são reproduzidos sem alteração.',
    loading: 'Lendo os avisos…',
    loadError: 'Não foi possível ler os avisos de terceiros desta instalação.',
    emptyHost: 'Os avisos de terceiros aparecem no aplicativo instalado.',
    summaryComplete: '{count} componentes de terceiros.',
    summaryPartial: '{count} componentes de terceiros. Alguns textos de licença ainda estão sendo reunidos.',
    summaryWhere:
      ' Os textos longos ficam na pasta notices/licenses, dentro da pasta em que o aplicativo foi instalado.',
    noticesAria: 'Textos de licença de terceiros'
  },
  diagnostics: {
    title: 'Diagnóstico',
    description:
      'Se o Spock Studio está pronto neste computador e, quando algo não está, o que fazer. Para o suporte, copie as informações.',
    supportTitle: 'Para o suporte',
    supportDescription:
      'O texto copiado traz as verificações, a versão e o registro recente. Não inclui chave, caminho de projeto nem conteúdo do que você faz.',
    copy: 'Copiar informações',
    copied: 'Informações copiadas.',
    copyFailed: 'Não foi possível copiar. Selecione o texto da tela e copie à mão.',
    checksTitle: 'Verificações',
    checksDescription: 'O que o Spock Studio confere neste computador e o que fazer quando algo não está certo.',
    recheck: 'Verificar de novo',
    toolsDisclosure: 'Ver cada ferramenta',
    toolsHint: 'O Spock procura estas ferramentas de linha de comando. Ele não confere o login de nenhuma delas.',
    logTitle: 'Registro recente',
    logDescription:
      'As últimas linhas do motor e do aplicativo. Chaves e caminhos de pasta são trocados por marcadores antes de aparecer aqui.',
    logRefresh: 'Atualizar',
    logLoading: 'Lendo o registro…',
    logError: 'Não foi possível ler o registro.',
    logEmptyHost: 'Sem motor local, não há registro nesta prévia.',
    logEmpty: 'Nenhuma linha ainda.',
    logSearch: 'Buscar no registro',
    logSearchPlaceholder: 'Um pedaço da mensagem',
    logFilterAria: 'Filtrar por origem',
    logTruncated: 'Mostrando as {shown} linhas mais recentes de {total}. Refine a busca para ver as outras.',
    logNoMatch: 'Nenhuma linha combina com a busca e a origem escolhidas.',
    sourceMotor: 'Motor',
    sourceHost: 'Aplicativo',
    checkState: {
      ok: 'Certo',
      normal: 'Normal',
      attention: 'Atenção',
      problem: 'Problema',
      waiting: 'Aguardando'
    }
  },
  errorReporting: {
    title: 'Envio de erros',
    description:
      'Ligado por padrão: o Spock Studio envia ao time que o mantém um relatório de cada erro inesperado, para ele ser corrigido. Você pode desligar quando quiser.',
    unavailable: 'Esta versão do Spock Studio foi montada sem um destino para os relatórios, então nada é enviado.',
    noStorage:
      'Este computador não guarda as preferências do aplicativo, então não há como lembrar a sua escolha. Por isso o envio fica desligado.',
    checkbox: 'Enviar relatórios de erro',
    checkboxHint:
      'Vale só neste computador. Ao desligar, a interface e o aplicativo param de enviar na hora; o motor, na próxima vez que você abrir o Spock Studio.',
    applying: 'Aplicando…',
    disclosure: 'O que é enviado e o que nunca é',
    sentTitle: 'Enviado',
    neverTitle: 'Nunca enviado',
    sent0: 'O tipo e a mensagem do erro, e o rastro de onde ele aconteceu no código do aplicativo.',
    sent1: 'A versão do Spock Studio, o sistema operacional e a versão do navegador interno.',
    never0: 'Chaves, senhas e tokens: o que parecer segredo é trocado por um marcador antes de sair do computador.',
    never1: 'Caminhos de pasta e endereços de e-mail, também trocados por marcadores.',
    never2: 'Nome de projeto, texto dos seus pedidos e conteúdo de arquivos.',
    never3: 'Quem você é: nenhum nome, endereço de rede ou nome do computador.',
    never4: 'O que você clicou ou visitou na tela antes do erro, e nenhuma gravação da tela.',
    noticeTitle: 'Relatórios de erro anônimos',
    noticeBody:
      'O Spock Studio envia ao time que o mantém um relatório de cada erro inesperado, sem chaves, caminhos de pasta, nomes de projeto nem o que você pede. Você pode desligar quando quiser.',
    noticeLink: 'Ver o que é enviado e desligar',
    noticeDismiss: 'Entendi'
  }
};
