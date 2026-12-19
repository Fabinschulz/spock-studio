export type AssessmentTab = 'summary' | 'map' | 'plan' | 'data' | 'execution' | 'report';

interface StageLike {
  name: string;
  state: string;
  reason: string | null;
}

/** A aba onde cada etapa do motor se resolve. Aprovar e relatar não têm aba própria: moram no Plano e no Relatório. */
const STAGE_TAB: Record<string, AssessmentTab> = {
  environment: 'summary',
  understanding: 'map',
  planning: 'plan',
  approval: 'plan',
  data: 'data',
  execution: 'execution',
  judgment: 'execution',
  report: 'report'
};

export const stageTab = (name: string): AssessmentTab => STAGE_TAB[name] ?? 'summary';

export interface NextStep {
  /** O que a pessoa faz agora, em uma frase. */
  text: string;
  tab: AssessmentTab;
  /** A etapa do motor a que a frase se refere; a tela a marca como a atual. */
  stage: string | null;
}

/** O ambiente passou na conferência do motor: sem isso a execução fica bloqueada. */
export const environmentReady = (stages: StageLike[]): boolean =>
  stages.some((stage) => stage.name === 'environment' && stage.state === 'done');

const stateOf = (stages: StageLike[], name: string): string =>
  stages.find((stage) => stage.name === name)?.state ?? 'pending';

/**
 * O próximo passo, lido só do que o motor já gravou nas etapas. Conhecer o sistema, os dados de teste e o julgamento não
 * seguram o caminho: o plano pode ser aprovado sem o mapa e sem dados. Quem decide continua sendo o motor; aqui só se aponta.
 */
export function nextStep(stages: StageLike[], cancelled: boolean): NextStep | null {
  if (cancelled) return null;
  const environment = stateOf(stages, 'environment');
  if (environment !== 'done') {
    return {
      text:
        environment === 'failed' || environment === 'blocked'
          ? 'O ambiente não passou na conferência. Confira o endereço e as credenciais.'
          : 'Conferir o ambiente que será avaliado.',
      tab: 'summary',
      stage: 'environment'
    };
  }
  if (stateOf(stages, 'planning') !== 'done') {
    return { text: 'Gravar ou escolher o plano de testes.', tab: 'plan', stage: 'planning' };
  }
  const execution = stateOf(stages, 'execution');
  if (execution === 'running') {
    return { text: 'Acompanhar a execução em andamento.', tab: 'execution', stage: 'execution' };
  }
  if (stateOf(stages, 'approval') !== 'done') {
    return { text: 'Revisar o plano e aprovar a execução.', tab: 'plan', stage: 'approval' };
  }
  if (execution === 'failed' || execution === 'blocked') {
    return { text: 'A execução não terminou. Veja o que a bloqueou.', tab: 'execution', stage: 'execution' };
  }
  if (stateOf(stages, 'report') === 'done') {
    return { text: 'Ler o relatório da última execução.', tab: 'report', stage: 'report' };
  }
  return { text: 'Ver o resultado da execução.', tab: 'execution', stage: 'execution' };
}
