/** O que a pessoa precisa para conectar uma ferramenta: onde criar a credencial, em que ordem, e como o Spock Studio a usa. */
export interface ConnectorGuide {
  /** Uma frase na lista de ferramentas: para que serve conectar. */
  summary: string;
  title: string;
  /** Quanto a pessoa leva para seguir os passos, dito do mesmo jeito que o guia sempre disse. */
  estimate: string;
  steps: readonly string[];
  link: { label: string; url: string };
  /** O que o Spock Studio faz com a credencial e como revogá-la. */
  afterNote: string;
}

const GUIDES: Readonly<Record<string, ConnectorGuide>> = {
  github: {
    summary: 'Deixa o Spock Studio ler os pull requests e as issues dos seus repositórios.',
    title: 'Como criar o token do GitHub',
    estimate: 'cerca de 1 minuto',
    steps: [
      'Clique em “Abrir o GitHub” abaixo. Se o GitHub pedir, entre na sua conta.',
      'Em “Token name”, escreva Spock Studio. Em “Expiration”, escolha a validade (30 dias é um bom começo).',
      'Em “Repository access”, escolha “Only select repositories” e marque os repositórios que o Spock vai ler. Um repositório que ainda não existe você adiciona depois.',
      'Em “Permissions”, abra “Repository permissions” e deixe “Issues” e “Pull requests” como “Read-only”.',
      'Clique em “Generate token” e copie o token (começa com github_pat_). O GitHub só mostra o token uma vez.',
      'Cole o token no campo “Token de acesso pessoal” abaixo e clique em Salvar conexão.'
    ],
    link: { label: 'Abrir o GitHub para criar o token', url: 'https://github.com/settings/personal-access-tokens/new' },
    afterNote:
      'Com “Read-only”, o Spock Studio só lê. Para criar, comentar, aprovar ou mesclar pull requests por aqui, o token precisa de “Pull requests: Read and write”, e o Spock só escreve quando você confirma cada ação na tela. O token fica guardado no cofre deste computador e você pode revogá-lo quando quiser em github.com/settings/personal-access-tokens.'
  },
  jira: {
    summary: 'Deixa o Spock Studio ler as tarefas e o andamento dos seus projetos no Jira.',
    title: 'Como criar o token do Jira',
    estimate: 'cerca de 1 minuto',
    steps: [
      'Clique em “Abrir a página de tokens da Atlassian” abaixo e entre com a conta que você usa no Jira.',
      'Clique em “Create API token”, dê o nome Spock Studio e escolha a validade.',
      'Clique em “Create” e depois em “Copy”. A Atlassian só mostra o token uma vez.',
      'Preencha o endereço do site: é o endereço que você usa para abrir o Jira, como https://sua-empresa.atlassian.net.',
      'Preencha o e-mail da mesma conta Atlassian, cole o token no campo “Token de API” e clique em Salvar conexão.'
    ],
    link: {
      label: 'Abrir a página de tokens da Atlassian',
      url: 'https://id.atlassian.com/manage-profile/security/api-tokens'
    },
    afterNote:
      'O token tem o mesmo acesso da sua conta no Jira e o Spock Studio só lê. Ele fica guardado no cofre deste computador e você pode revogá-lo na mesma página de tokens.'
  }
};

/** O token com escopos tem passos próprios: o mesmo formulário, mas outra página de criação e outros escopos a marcar. */
const SCOPED_GUIDES: Readonly<Record<string, ConnectorGuide>> = {
  jira: {
    summary: 'Deixa o Spock Studio ler as tarefas e o andamento dos seus projetos no Jira.',
    title: 'Como criar o token do Jira com escopos',
    estimate: 'cerca de 1 minuto',
    link: {
      label: 'Abrir a página de tokens da Atlassian',
      url: 'https://id.atlassian.com/manage-profile/security/api-tokens'
    },
    steps: [
      'Clique em “Abrir a página de tokens da Atlassian” abaixo e entre com a conta que você usa no Jira.',
      'Clique em “Create API token with scopes”, dê o nome Spock Studio e escolha a validade (até 1 ano).',
      'Escolha o app Jira e marque os escopos read:jira-work e read:jira-user. Não precisa de mais nenhum, a não ser que queira que o Spock Studio publique o resultado de uma avaliação no Jira: aí marque também write:jira-work.',
      'Clique em “Create” e depois em “Copy”. A Atlassian só mostra o token uma vez.',
      'Preencha o endereço do site: é o endereço que você usa para abrir o Jira, como https://sua-empresa.atlassian.net.',
      'Preencha o e-mail da mesma conta Atlassian, cole o token no campo “Token de API” e clique em Salvar conexão.'
    ],
    afterNote:
      'O token só alcança o que os escopos permitem e o Spock Studio só lê, a menos que você inclua write:jira-work para publicar resultados de avaliação (sempre com prévia e confirmação sua). Ele fica guardado no cofre deste computador e você pode revogá-lo na mesma página de tokens. A Atlassian revoga tokens pessoais sem uso por 90 dias (a partir de 1º de março de 2027): se isso acontecer, crie outro e use “Atualizar credencial”.'
  }
};

/** O guia da ferramenta; com `scoped`, o do token com escopos quando a ferramenta tiver um. */
export function guideFor(provider: string, scoped = false): ConnectorGuide | undefined {
  return (scoped ? SCOPED_GUIDES[provider] : undefined) ?? GUIDES[provider];
}

/**
 * A família do serviço, para agrupar e filtrar a lista. O contrato do conector não traz categoria: este é um rótulo só de
 * apresentação, e um provedor que a tela ainda não conhece cai em «Outros» em vez de ficar sem grupo.
 */
const CATEGORIES: Readonly<Record<string, string>> = {
  github: 'Código e revisão',
  jira: 'Gestão de tarefas'
};

export const OTHER_CATEGORY = 'Outros';

export function categoryFor(provider: string): string {
  return CATEGORIES[provider] ?? OTHER_CATEGORY;
}

/** O que fazer antes de conectar pelo login da ferramenta de linha de comando, por provedor. */
const CLI_STEPS: Readonly<Record<string, readonly string[]>> = {
  github: [
    'Instale o GitHub CLI (gh) se ainda não tiver: https://cli.github.com.',
    'Num terminal, rode gh auth login e entre na conta que enxerga os repositórios que o Spock vai ler.',
    'Volte aqui e clique em Salvar conexão. O Spock pede o token ao gh (gh auth token) na hora de ler e não o guarda.'
  ]
};

export function cliStepsFor(provider: string): readonly string[] {
  return CLI_STEPS[provider] ?? [];
}

/** O que acontece ao entrar com a conta do provedor, por provedor: não há credencial a criar nem a colar. */
const OAUTH_STEPS: Readonly<Record<string, readonly string[]>> = {
  jira: [
    'Preencha o endereço do site: é o endereço que você usa para abrir o Jira, como https://sua-empresa.atlassian.net.',
    'Clique em “Entrar com a conta Atlassian”. O navegador do sistema abre a página da Atlassian.',
    'Entre com a conta que você usa no Jira, confira o que o Spock Studio pede (só leitura) e aceite.',
    'Volte ao Spock Studio: ele confere o acesso e a conexão aparece na lista. Se mudar de ideia, clique em Cancelar.'
  ]
};

export function oauthStepsFor(provider: string): readonly string[] {
  return OAUTH_STEPS[provider] ?? [];
}

const SITE_EXAMPLE = 'Use o endereço do seu Jira, como https://sua-empresa.atlassian.net.';

/** “empresa.atlassian.net/jira/projects” vira “https://empresa.atlassian.net”: só o endereço do site conta. */
export function normalizeJiraSite(value: string): string {
  const trimmed = value.trim();
  if (trimmed === '') return '';
  try {
    const url = new URL(/^https?:\/\//i.test(trimmed) ? trimmed : `https://${trimmed}`);
    return `https://${url.hostname.toLowerCase()}`;
  } catch {
    return trimmed;
  }
}

/** Nulo quando o valor serve; senão, o que corrigir, em uma frase. */
export function fieldProblem(provider: string, field: string, value: string): string | null {
  const text = value.trim();
  if (text === '') return null;
  if (provider === 'jira' && field === 'site') {
    return /^https:\/\/[a-z0-9-]+\.atlassian\.net$/.test(normalizeJiraSite(text)) ? null : SITE_EXAMPLE;
  }
  if (provider === 'jira' && field === 'email') {
    return /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(text)
      ? null
      : 'Informe o e-mail completo da conta, como nome@empresa.com.br.';
  }
  if (field === 'token') {
    if (/^https?:\/\//i.test(text)) return 'Isto é um endereço, não um token. Cole o token que você copiou ao criá-lo.';
    if (text.length < 8) return 'O token parece incompleto. Cole o token inteiro, exatamente como foi copiado.';
  }
  return null;
}
