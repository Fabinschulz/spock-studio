import type { QaHandoff } from '@/shared/schema';

/**
 * As etapas dos testes de interface, como a pessoa as enxerga. Cada etapa só aparece com o estado que o motor já gravou: o que o Spock
 * não faz (subir a aplicação, instalar dependência, coletar valor de variável) fica em `qaFlowLimits`, como limite, e nunca como etapa.
 */
export type FlowStepState = 'done' | 'running' | 'attention' | 'waiting' | 'unavailable' | 'unknown';

export interface FlowStep {
  id: 'prepare' | 'flow' | 'scenarios' | 'execution' | 'evidence' | 'report' | 'jira';
  label: string;
  state: FlowStepState;
  detail: string;
}

/** Só o que a leitura precisa da avaliação e da execução: o formato completo fica no esquema do motor. */
export interface FlowAssessment {
  stages: readonly { name: string; state: string; reason: string | null }[];
}

export interface FlowExecution {
  state: string;
  totals: { passed: number; failed: number; blocked: number; inconclusive: number; notRun: number };
  scenarios: readonly { evidence: readonly unknown[] }[];
}

export interface FlowPublication {
  state: string;
}

/** `unknown`: a conexão não pôde ser consultada agora. `none`: não há Jira conectado com acesso de escrita. */
export type FlowJira = { status: 'unknown' } | { status: 'none'; reason: string | null } | { status: 'ready' };

export interface FlowInput {
  handoff: QaHandoff;
  /** `null`: ainda não existe avaliação criada a partir desta tarefa. */
  assessment: FlowAssessment | null;
  execution: FlowExecution | null;
  publications: readonly FlowPublication[];
  jira: FlowJira;
}

export const FLOW_STATE_LABEL: Record<FlowStepState, string> = {
  done: 'Concluída',
  running: 'Em andamento',
  attention: 'Pede atenção',
  waiting: 'Ainda não iniciada',
  unavailable: 'Indisponível',
  unknown: 'Não deu para conferir'
};

const plural = (count: number, one: string, many: string) => `${count} ${count === 1 ? one : many}`;

const stageState = (assessment: FlowAssessment | null, name: string) =>
  assessment?.stages.find((stage) => stage.name === name) ?? null;

function executionStep(assessment: FlowAssessment | null, execution: FlowExecution | null): FlowStep {
  const label = 'Execução dos testes';
  if (!assessment) {
    return {
      id: 'execution',
      label,
      state: 'waiting',
      detail:
        'Ainda não há avaliação desta tarefa. Em “Iniciar testes de interface” você confere o ambiente, informa o endereço e aprova o plano antes de rodar.'
    };
  }
  const stage = stageState(assessment, 'execution');
  const totals = execution
    ? ` ${plural(execution.totals.passed, 'cenário passou', 'cenários passaram')}, ${execution.totals.failed} falharam, ${execution.totals.blocked} bloqueados.`
    : '';
  if (stage?.state === 'running') return { id: 'execution', label, state: 'running', detail: 'Rodando agora.' };
  if (stage?.state === 'done') {
    return { id: 'execution', label, state: 'done', detail: `A última execução terminou.${totals}` };
  }
  if (stage?.state === 'failed' || stage?.state === 'blocked') {
    return {
      id: 'execution',
      label,
      state: 'attention',
      detail: stage.reason ?? 'A execução não terminou. Veja o que a bloqueou na avaliação.'
    };
  }
  return {
    id: 'execution',
    label,
    state: 'waiting',
    detail: 'A avaliação existe, mas o plano ainda não foi executado. A execução só começa depois da sua aprovação.'
  };
}

function evidenceStep(execution: FlowExecution | null): FlowStep {
  const label = 'Evidências';
  if (!execution) {
    return {
      id: 'evidence',
      label,
      state: 'waiting',
      detail: 'As evidências nascem da execução: ainda não há nenhuma.'
    };
  }
  const count = execution.scenarios.reduce((sum, scenario) => sum + scenario.evidence.length, 0);
  return count > 0
    ? {
        id: 'evidence',
        label,
        state: 'done',
        detail: `${plural(count, 'evidência gravada', 'evidências gravadas')} na execução.`
      }
    : { id: 'evidence', label, state: 'attention', detail: 'A execução não gravou nenhuma evidência.' };
}

function reportStep(assessment: FlowAssessment | null): FlowStep {
  const label = 'Consolidação do resultado';
  const stage = stageState(assessment, 'report');
  return stage?.state === 'done'
    ? { id: 'report', label, state: 'done', detail: 'O relatório da última execução está pronto.' }
    : { id: 'report', label, state: 'waiting', detail: 'O relatório é montado depois da execução.' };
}

function jiraStep({ jira, publications }: Pick<FlowInput, 'jira' | 'publications'>): FlowStep {
  const label = 'Publicação no Jira';
  const published = publications.find((publication) => publication.state === 'published');
  if (published) {
    return { id: 'jira', label, state: 'done', detail: 'O resultado foi publicado no Jira, com a sua confirmação.' };
  }
  if (jira.status === 'unknown') {
    return { id: 'jira', label, state: 'unknown', detail: 'Não deu para consultar as conexões com o Jira agora.' };
  }
  if (jira.status === 'none') {
    return {
      id: 'jira',
      label,
      state: 'unavailable',
      detail:
        jira.reason ??
        'Não há Jira conectado por token de API com permissão de escrita. O resultado fica no relatório; nada é publicado.'
    };
  }
  return {
    id: 'jira',
    label,
    state: 'waiting',
    detail: 'Disponível. Nada é publicado sozinho: o Spock mostra a prévia e só envia depois da sua confirmação.'
  };
}

export function qaFlowSteps({ handoff, assessment, execution, publications, jira }: FlowInput): FlowStep[] {
  const { change, screens, scenarios, routeMap } = handoff;
  const executable = scenarios.filter((scenario) => scenario.executable).length;

  return [
    {
      id: 'prepare',
      label: 'Preparação',
      state: change.uncommittedChanges ? 'attention' : 'done',
      detail: change.uncommittedChanges
        ? `${plural(change.changedFiles, 'arquivo alterado', 'arquivos alterados')} na branch. Há alteração sem commit: só o que foi commitado entra na leitura.`
        : `${plural(change.changedFiles, 'arquivo alterado', 'arquivos alterados')} na branch, lidos da worktree.`
    },
    {
      id: 'flow',
      label: 'Fluxo alterado',
      state: screens.length > 0 ? 'done' : 'attention',
      detail:
        screens.length > 0
          ? `${plural(screens.length, 'tela do mapa de rotas foi tocada', 'telas do mapa de rotas foram tocadas')}.`
          : routeMap.available
            ? 'O diff não toca nenhuma tela do mapa de rotas. O Spock não inventa uma.'
            : (routeMap.reason ?? 'Sem mapa de rotas: o Spock não sabe dizer quais telas mudaram.')
    },
    {
      id: 'scenarios',
      label: 'Cenários',
      state: scenarios.length > 0 ? 'done' : 'attention',
      detail:
        scenarios.length > 0
          ? `${plural(scenarios.length, 'cenário sugerido', 'cenários sugeridos')}; ${executable} ${executable === 1 ? 'roda' : 'rodam'} sem texto seu, o resto são critérios para você transformar em passos.`
          : 'Sem critérios de aceite nem telas detectadas: não há cenário a sugerir.'
    },
    executionStep(assessment, execution),
    evidenceStep(execution),
    reportStep(assessment),
    jiraStep({ jira, publications })
  ];
}

/**
 * O que o Spock NÃO faz neste caminho. É dito como limite, não como etapa, para ninguém esperar que a aplicação suba sozinha.
 * Os comandos de início vêm do que o motor leu nos arquivos do projeto; ele não os executa.
 */
export function qaFlowLimits(handoff: QaHandoff): string[] {
  const commands = handoff.readiness.startCommands.map((entry) => entry.command);
  return [
    commands.length > 0
      ? `O Spock não sobe a aplicação nem instala dependências. Ela precisa estar rodando antes da execução (o projeto declara: ${commands.join('; ')}).`
      : 'O Spock não sobe a aplicação nem instala dependências. Ela precisa estar rodando antes da execução.',
    'O Spock não lê os valores das variáveis de ambiente: só os nomes aparecem. Usuário e senha de teste você informa na avaliação e ficam só na memória do motor.',
    ...handoff.limitations
  ];
}
