import type { Tone } from '@/shared/components';

/** Produção não está na lista de propósito: o Spock não avalia produção nesta versão. */
export const ENVIRONMENT_KINDS = [
  { value: 'local', label: 'Neste computador' },
  { value: 'development', label: 'Desenvolvimento' },
  { value: 'staging', label: 'Homologação' },
  { value: 'other', label: 'Outro ambiente autorizado' }
] as const;

export const DEFAULT_KIND = 'local';

/** Um tipo que a tela ainda não conhece aparece como veio. */
export function kindLabel(kind: string): string {
  return ENVIRONMENT_KINDS.find((item) => item.value === kind)?.label ?? kind;
}

const STAGE_LABELS: Record<string, string> = {
  environment: 'Ambiente',
  understanding: 'Conhecer o sistema',
  planning: 'Planejar',
  approval: 'Aprovar o plano',
  data: 'Dados de teste',
  execution: 'Executar',
  judgment: 'Julgar',
  report: 'Relatar'
};

export const stageLabel = (name: string): string => STAGE_LABELS[name] ?? name;

const STATE_LABELS: Record<string, string> = {
  pending: 'Pendente',
  running: 'Em execução',
  done: 'Concluída',
  blocked: 'Bloqueada',
  failed: 'Falhou',
  skipped: 'Pulada'
};

export const stageStateLabel = (state: string): string => STATE_LABELS[state] ?? state;

export function stageTone(state: string): Tone {
  if (state === 'done') return 'success';
  if (state === 'failed' || state === 'blocked') return 'danger';
  if (state === 'running') return 'info';
  return 'neutral';
}

const REASON_LABELS: Record<string, string> = {
  declaration: 'a linha que declara foi alterada',
  component: 'o arquivo do componente foi alterado',
  removed: 'o arquivo que declara foi apagado',
  file: 'o arquivo que declara foi alterado fora das rotas',
  layout: 'a moldura em volta foi alterada'
};

export const regressionReasonLabel = (reason: string): string => REASON_LABELS[reason] ?? reason;

export const CRITICALITIES = [
  { value: 'critical', label: 'Crítico' },
  { value: 'high', label: 'Alto' },
  { value: 'medium', label: 'Médio' },
  { value: 'low', label: 'Baixo' }
] as const;

export const criticalityLabel = (value: string): string =>
  CRITICALITIES.find((item) => item.value === value)?.label ?? value;

export function criticalityTone(value: string): Tone {
  if (value === 'critical') return 'danger';
  if (value === 'high') return 'warning';
  return 'neutral';
}

/** Fato foi lido do diff e do mapa; inferência foi deduzida, e o texto nunca a diz com a voz de certeza. */
export const impactNatureLabel = (nature: string): string => (nature === 'fact' ? 'Fato' : 'Inferência');

export const impactConfidenceLabel = (confidence: string): string =>
  confidence === 'high' ? 'Confiança alta' : confidence === 'medium' ? 'Confiança média' : 'Confiança baixa';

const IMPACT_SOURCE_LABELS: Record<string, string> = {
  git_diff_lines: 'linhas alteradas no git',
  git_diff_file: 'arquivo alterado no git',
  route_map: 'mapa de rotas do código'
};

export const impactSourcesLabel = (sources: string[]): string =>
  sources.map((source) => IMPACT_SOURCE_LABELS[source] ?? source).join(' e ');

/** Uma tela ou um endpoint do mapa, como a pessoa o leria: "GET /api/pedidos" ou "tela /pedidos". */
export function surfaceRefLabel(ref: { kind: string; path: string | null; method: string | null }): string {
  const target = ref.path ?? 'caminho montado em execução';
  if (ref.kind === 'endpoint') return `${ref.method ?? 'GET'} ${target}`;
  return ref.kind === 'layout' ? `moldura ${target}` : `tela ${target}`;
}

export const assessmentStateLabel = (state: string): string =>
  state === 'open' ? 'Aberta' : state === 'cancelled' ? 'Cancelada' : state;

/** O indício de autenticação que a conferência viu, dito como indício: uma aplicação pode exigir login sem nenhum dos dois. */
export function authenticationHint(hint: string): string | null {
  if (hint === 'login_redirect') return 'A aplicação levou para uma tela de entrada: ela provavelmente pede login.';
  if (hint === 'challenge') return 'A aplicação respondeu pedindo autenticação: ela provavelmente pede login.';
  return null;
}

const SOURCE_LABELS: Record<string, string> = {
  repository: 'Repositório git',
  'not-repository': 'A pasta não é um repositório git',
  'git-unavailable': 'O git não respondeu'
};

export const sourceLabel = (state: string): string => SOURCE_LABELS[state] ?? state;

const ITEM_KIND_LABELS: Record<string, string> = {
  page: 'Tela',
  redirect: 'Redirecionamento',
  layout: 'Layout',
  endpoint: 'Endpoint',
  broken_link: 'Link que não abre'
};

export const itemKindLabel = (kind: string): string => ITEM_KIND_LABELS[kind] ?? kind;

export const originLabel = (origin: string): string =>
  origin === 'code' ? 'Código' : origin === 'observed' ? 'Aplicação aberta' : origin;

/** Uma origem por linha: linhas vazias e repetidas saem. */
export function splitLines(text: string): string[] {
  return [
    ...new Set(
      text
        .split(/\r?\n/)
        .map((line) => line.trim())
        .filter((line) => line.length > 0)
    )
  ];
}

const SCENARIO_STATE_LABELS: Record<string, string> = {
  passed: 'Passou',
  failed: 'Falhou',
  blocked: 'Bloqueado',
  inconclusive: 'Sem conclusão',
  not_run: 'Não rodou'
};

export const scenarioStateLabel = (state: string): string => SCENARIO_STATE_LABELS[state] ?? state;

export function scenarioTone(state: string): Tone {
  if (state === 'passed') return 'success';
  if (state === 'failed') return 'danger';
  if (state === 'blocked' || state === 'inconclusive') return 'warning';
  return 'neutral';
}

const FAILURE_CLASS_LABELS: Record<string, string> = {
  functional: 'Funcional',
  infrastructure: 'Infraestrutura',
  timeout: 'Tempo esgotado',
  authentication: 'Autenticação',
  data: 'Dados de teste',
  plan: 'Plano'
};

const FAILURE_CLASS_HINTS: Record<string, string> = {
  functional: 'A aplicação se comportou diferente do esperado: vale abrir um defeito.',
  infrastructure:
    'O problema foi do navegador, da rede, da API ou do Spock, e não da aplicação: confira o ambiente e rode de novo.',
  timeout: 'Faltou tempo: a aplicação pode estar lenta ou o passo pede um prazo maior.',
  authentication: 'Falta a credencial de teste: informe-a de novo e rode.',
  data: 'Os dados de teste não foram criados: nenhum cenário que dependia deles rodou.',
  plan: 'O plano precisa de ajuste ou de confirmação antes de rodar de novo.'
};

export const failureClassLabel = (failureClass: string): string => FAILURE_CLASS_LABELS[failureClass] ?? failureClass;

export const failureClassHint = (failureClass: string): string => FAILURE_CLASS_HINTS[failureClass] ?? '';

const STEP_STATE_LABELS: Record<string, string> = {
  done: 'Feito',
  unmet: 'Não se cumpriu',
  blocked: 'Não pôde ser feito',
  skipped: 'Pulado'
};

export const stepStateLabel = (state: string): string => STEP_STATE_LABELS[state] ?? state;

const A11Y_STATUS_LABELS: Record<string, string> = {
  passed: 'Atende',
  violated: 'Não atende',
  not_applicable: 'Sem elemento na página'
};

export const a11yStatusLabel = (status: string): string => A11Y_STATUS_LABELS[status] ?? status;

const EXECUTION_STATE_LABELS: Record<string, string> = {
  running: 'Executando',
  finished: 'Terminou',
  cancelled: 'Cancelada',
  interrupted: 'Interrompida',
  failed: 'Não chegou a executar'
};

export const executionStateLabel = (state: string): string => EXECUTION_STATE_LABELS[state] ?? state;

export function executionTone(state: string): Tone {
  if (state === 'finished') return 'success';
  if (state === 'running') return 'info';
  if (state === 'failed' || state === 'interrupted') return 'danger';
  return 'neutral';
}

/** A impressão do plano é longa: o começo basta para a pessoa reconhecer de qual plano se fala. */
export const shortHash = (hash: string): string => hash.slice(0, 12);

/** Na ordem do motor: a tela mostra a contagem por tipo sempre na mesma ordem. */
export const FAILURE_CLASS_ORDER = [
  'functional',
  'infrastructure',
  'timeout',
  'authentication',
  'data',
  'plan'
] as const;

const VERDICT_LABELS: Record<string, string> = {
  approved: 'Aprovado',
  approved_with_caveats: 'Aprovado com ressalvas',
  inconclusive: 'Não conclusivo',
  rejected: 'Reprovado'
};

/** O veredito sai de regra fixa sobre a criticidade dos cenários; um código que a tela não conhece aparece como veio. */
export const verdictLabel = (verdict: string): string => VERDICT_LABELS[verdict] ?? verdict;

export function verdictTone(verdict: string): Tone {
  if (verdict === 'approved') return 'success';
  if (verdict === 'rejected') return 'danger';
  if (verdict === 'approved_with_caveats' || verdict === 'inconclusive') return 'warning';
  return 'neutral';
}

/** A taxa vira porcentagem inteira; sem cenário que conte, nenhum número, porque zero seria uma afirmação. */
export const rateLabel = (rate: number | null): string => (rate === null ? 'sem base' : `${Math.round(rate * 100)}%`);

/** O pior resultado entre os cenários que percorrem um item do mapa, ou a falta deles. */
export const coverageResultLabel = (result: string): string =>
  result === 'none' ? 'Nenhum cenário' : scenarioStateLabel(result);

export function coverageResultTone(result: string): Tone {
  if (result === 'none') return 'neutral';
  return scenarioTone(result);
}

export const surfaceKindLabel = (kind: string): string =>
  kind === 'page' ? 'Tela' : kind === 'endpoint' ? 'Endpoint' : kind;
