import type { MessageTree } from '../types';

export const ptBR: MessageTree = {
  shell: {
    home: 'Início',
    project: 'Projeto',
    work: 'Trabalho',
    management: 'Gestão',
    connections: 'Conexões',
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
  }
};
