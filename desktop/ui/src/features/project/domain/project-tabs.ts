export const PROJECT_TABS = ['overview', 'capabilities', 'integrations', 'runs', 'governance'] as const;
export type ProjectTab = (typeof PROJECT_TABS)[number];

export const PROJECT_TAB_LABEL: Record<ProjectTab, string> = {
  overview: 'Visão geral',
  capabilities: 'Capacidades',
  integrations: 'Integrações',
  runs: 'Execuções',
  governance: 'Governança'
};

const PARAM = 'aba';

/** Nomes na URL em português, como o resto dos endereços do app; a visão geral é a aba sem parâmetro. */
const SLUG: Record<Exclude<ProjectTab, 'overview'>, string> = {
  capabilities: 'capacidades',
  integrations: 'integracoes',
  runs: 'execucoes',
  governance: 'governanca'
};

/** Um valor que não é aba (link antigo ou digitado à mão) cai na visão geral. */
export function readProjectTab(params: URLSearchParams): ProjectTab {
  const slug = params.get(PARAM);
  const found = (Object.entries(SLUG) as [Exclude<ProjectTab, 'overview'>, string][]).find(
    ([, value]) => value === slug
  );
  return found ? found[0] : 'overview';
}

/** Troca só a aba: os outros parâmetros do endereço seguem como estavam. */
export function writeProjectTab(params: URLSearchParams, tab: ProjectTab): URLSearchParams {
  const next = new URLSearchParams(params);
  if (tab === 'overview') next.delete(PARAM);
  else next.set(PARAM, SLUG[tab]);
  return next;
}
