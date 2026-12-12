import type { Tone } from '@/shared/components';

/** Um código que a tela não conhece aparece como veio: dizer outra coisa seria inventar. */
const STATE: Record<string, { label: string; tone: Tone }> = {
  open: { label: 'Aberta', tone: 'neutral' },
  implementing: { label: 'Implementando', tone: 'info' },
  verifying: { label: 'Verificando', tone: 'info' },
  delivered: { label: 'Entregue', tone: 'success' },
  abandoned: { label: 'Parada com pendência', tone: 'warning' },
  closed: { label: 'Encerrada', tone: 'neutral' }
};

export const traceState = (state: string) => STATE[state] ?? { label: state, tone: 'neutral' as Tone };

const TASK_KIND: Record<string, string> = {
  bugfix: 'Correção',
  feature: 'Funcionalidade',
  refactor: 'Refatoração',
  investigation: 'Investigação',
  security: 'Segurança',
  other: 'Outra tarefa'
};

const TASK_RISK: Record<string, string> = { low: 'baixo', medium: 'médio', high: 'alto' };

export const taskKindLabel = (kind: string) => TASK_KIND[kind] ?? kind;
export const taskRiskLabel = (risk: string) => TASK_RISK[risk] ?? risk;

const PLAN_STEP: Record<string, string> = {
  context: 'contexto',
  impact: 'impacto',
  tests: 'testes',
  review: 'revisão',
  delivery: 'entrega',
  decisions: 'decisões',
  version_check: 'conferência de versões',
  architecture_reference: 'referência de arquitetura',
  architecture_assessment: 'avaliação de arquitetura',
  knowledge: 'proposta de conhecimento'
};

export const planStepLabel = (step: string) => PLAN_STEP[step] ?? step;

/** Passos do pedido que o Spock não tem como ver acontecer, por mais que tenham acontecido. */
export const UNOBSERVABLE_PLAN_STEPS: ReadonlySet<string> = new Set(['tests']);

/**
 * As lacunas falam em "não visto": o Spock só enxerga o que foi gravado. Cada frase diz o que ele viu, sem afirmar o que
 * aconteceu fora do que ele registra.
 */
export function gapText(gap: string): string {
  const [code, argument] = splitGap(gap);
  switch (code) {
    case 'required_step_not_seen':
      return `O passo obrigatório "${planStepLabel(argument ?? '')}" do pedido não foi visto.`;
    case 'review_not_run_after_changes':
      return 'As alterações foram lidas e nenhuma revisão foi vista depois disso.';
    case 'fix_requested_not_rechecked':
      return 'Uma correção foi pedida e nenhuma revisão foi vista depois do pedido.';
    case 'last_review_rejected':
      return 'A última revisão desta sessão foi reprovada.';
    case 'boot_record_not_found':
      return 'O registro do pedido desta sessão não foi encontrado; talvez já tenha sido apagado pela retenção.';
    case 'overlapping_connections':
      return 'Outra sessão da IDE estava ativa neste projeto ao mesmo tempo: os passos ligados só pelo horário podem ser de qualquer uma das duas.';
    default:
      return `Lacuna que esta versão do app não sabe descrever: ${gap}.`;
  }
}

function splitGap(gap: string): [string, string | null] {
  const at = gap.indexOf(':');
  return at < 0 ? [gap, null] : [gap.slice(0, at), gap.slice(at + 1)];
}

const STEP_KIND: Record<string, string> = {
  boot: 'Pedido',
  context: 'Contexto',
  tool: 'Ferramenta',
  review: 'Revisão',
  decision: 'Decisão',
  hook: 'Lembrete da IDE',
  denied: 'Recusado'
};

export const stepKindLabel = (kind: string) => STEP_KIND[kind] ?? kind;

const DECISION: Record<string, string> = {
  fix_requested: 'Correção pedida',
  dismissed_false_positive: 'Achado descartado como falso positivo',
  accepted_risk: 'Risco aceito',
  delivery_approved: 'Entrega aprovada',
  delivery_rejected: 'Entrega recusada'
};

const VERDICT: Record<string, string> = { approved: 'aprovada', rejected: 'reprovada' };

/** O nome do passo: o que a pessoa decidiu e o veredito da revisão em palavras; ferramenta e hook seguem como foram gravados. */
export function stepTitle(step: { kind: string; name: string; outcome: string }): string {
  if (step.kind === 'decision') return DECISION[step.name] ?? step.name;
  if (step.kind === 'review') {
    const verdict = VERDICT[step.outcome];
    return verdict ? `Revisão ${verdict}` : 'Revisão';
  }
  if (step.kind === 'boot') return 'Pedido de tarefa';
  if (step.kind === 'context') return CONTEXT[step.name] ?? step.name;
  if (step.kind === 'hook') return HOOK[step.name] ?? step.name;
  return step.name;
}

const CONTEXT: Record<string, string> = {
  'ide.mcp': 'Contexto entregue pelo servidor MCP',
  'ide.resource': 'Contexto entregue como recurso',
  'ide.hook': 'Contexto entregue por lembrete da IDE'
};

const HOOK: Record<string, string> = {
  session: 'Início da sessão',
  bootstrap: 'Contexto inicial',
  prompt: 'Novo pedido na IDE',
  stop: 'Fim do turno'
};

const TOOL_OUTCOME: Record<string, string> = { ok: 'concluída', refused: 'recusada' };

/** Só o desfecho que o registro de origem disse; vazio quando ele não disse nada. */
export const stepOutcomeText = (step: { kind: string; outcome: string }) =>
  step.kind === 'tool' ? (TOOL_OUTCOME[step.outcome] ?? null) : null;

export const LINK_TEXT = {
  exact: 'ligado à sessão',
  window: 'ligado só pelo horário'
} as const;

/** O que a projeção não vê, em palavras. Um código novo aparece como veio. */
const NOT_COVERED: Record<string, string> = {
  trace_id_not_recorded:
    'Nem toda sessão toca a tarefa do ciclo: sem o identificador dela, a unidade é a sessão da IDE.',
  handoff_not_recorded:
    'A entrega da tarefa ao agente só fica gravada quando a pessoa a faz pelo Spock; a retomada não.',
  code_authorship_not_recorded: 'Quem escreveu o código não é registrado.',
  tests_not_observed: 'Os testes não são vistos: o Spock não os roda nem sabe quem rodou.',
  end_of_turn_only_when_reminded: 'O fim do turno só deixa registro quando o Spock lembra algo.',
  design_decision_not_recorded: 'A decisão de projeto tomada na tarefa não é registrada.',
  lesson_reuse_counts_deliveries_not_tasks:
    'O reaparecimento de uma lição conta entregas de contexto à IDE, não tarefas.'
};

export const notCoveredText = (code: string) => NOT_COVERED[code] ?? code;

/** O sinal de lição da sessão; `none` não diz nada na tela. */
export function lessonText(lesson: { signal: string; proposed: number }): string | null {
  const parts: string[] = [];
  if (lesson.signal === 'root_cause_fix')
    parts.push('Houve uma correção revisada: a causa raiz pode valer um problema conhecido.');
  if (lesson.proposed > 0)
    parts.push(
      lesson.proposed === 1
        ? 'Esta sessão propôs 1 candidato de conhecimento.'
        : `Esta sessão propôs ${lesson.proposed} candidatos de conhecimento.`
    );
  return parts.length > 0 ? parts.join(' ') : null;
}

const COUNTED: Record<string, [string, string]> = {
  review: ['achado', 'achados'],
  context: ['fonte', 'fontes']
};

/** O que a contagem do passo conta depende do tipo: achados numa revisão, fontes numa entrega de contexto. */
export function itemsText(step: { kind: string; items: number | null }): string | null {
  if (step.items === null) return null;
  const [one, many] = COUNTED[step.kind] ?? ['item', 'itens'];
  return `${step.items} ${step.items === 1 ? one : many}`;
}
