import { DECISION_LABEL } from '@/features/delivery-decision';
import { NO_SPOCK_SOURCE, STEP_STATE_LABEL } from '@/features/pipeline-task';
import type { IterationView } from '@/shared/schema/delivery-decision';
import type {
  PipelineArtifact,
  PipelineReadiness,
  PipelineStep,
  PipelineSyncItem,
  PipelineTask
} from '@/shared/schema/pipeline';

import { ARTIFACT_LABEL, STAGE_TITLE } from './labels';

/**
 * As sete etapas da tela única, na ordem do ciclo. Cinco leem os passos do contrato do motor (`pipeline.steps.v1`); QA e Entrega não
 * são passos: QA vem dos artefatos auxiliares da tarefa e Entrega, das decisões da pessoa. Nada é inventado aqui: o estado de cada
 * etapa sai só do que o motor devolveu, e o que não tem dado fica `no_data`, nunca verde por omissão.
 */
export type StageId = 'demand' | 'planning' | 'engineering' | 'quality' | 'pullRequest' | 'qa' | 'delivery';

export type StageState = 'pending' | 'in_progress' | 'done' | 'blocked' | 'dismissed' | 'failed' | 'no_data';

export const STAGE_ORDER: readonly StageId[] = [
  'demand',
  'planning',
  'engineering',
  'quality',
  'pullRequest',
  'qa',
  'delivery'
];

/** Quais passos do contrato cada etapa agrupa. O motor exige a ordem estrita dos 16, então uma etapa pode esperar um passo de outra. */
export const STAGE_STEPS: Record<StageId, readonly string[]> = {
  demand: ['intake'],
  planning: ['feasibility', 'knowledge', 'impact', 'risk', 'tech_plan', 'plan_validation'],
  engineering: ['context', 'workspace', 'implementation', 'tests'],
  quality: ['code_review', 'judges', 'evals', 'evidence_consolidation'],
  pullRequest: ['pr_prepare'],
  qa: [],
  delivery: []
};

const QA_KINDS: readonly string[] = ['qa_handoff', 'qa_report'];
const NO_PRODUCER = 'no_producer';

export interface StepRow {
  id: string;
  name: string;
  state: PipelineStep['state'];
  applicability: PipelineStep['applicability'];
  reason: string | null;
  /** Quem alimenta o passo, dito pelo motor; `null` quando o motor não disse (versão anterior). */
  feed: string | null;
  /** De onde veio o artefato vigente do passo; `null` enquanto não há artefato. */
  basis: 'observed' | 'declared' | null;
  /** O que o motor diz que falta para o passo andar. */
  missing: string[];
  /**
   * Por que o passo ainda não tem registro, em uma frase: o que a última leitura do motor disse (`pipeline.task.sync`) ou, para o passo que o Spock não lê
   * de lugar nenhum, "sem produtor". `null` quando não há o que dizer.
   */
  note: string | null;
}

export interface StageEvidence {
  id: string;
  label: string;
  detail: string | null;
  basis: 'observed' | 'declared';
  by: 'engine' | 'agent' | 'person';
  at: string;
}

export interface CycleStage {
  id: StageId;
  title: string;
  state: StageState;
  /** Uma frase com o estado em palavras (o que já está, o que falta). */
  headline: string;
  /** Por que a etapa foi dispensada; vazio nas outras. */
  reason: string | null;
  /** O que falta, uma linha por pendência. */
  gaps: string[];
  steps: StepRow[];
  evidence: StageEvidence[];
  /** A próxima ação, dita em uma frase. */
  next: string;
}

export interface CycleInput {
  task: PipelineTask;
  readiness: readonly PipelineReadiness[];
  /** As decisões da pessoa; `null` quando não deu para ler (a etapa Entrega diz isso em vez de supor). */
  iterations: IterationView | null;
  /** O que cada adaptador leu na última sincronização; sem ele, só o passo sem produtor traz motivo. */
  syncItems?: readonly PipelineSyncItem[];
}

export function deriveCycle({ task, readiness, iterations, syncItems = [] }: CycleInput): CycleStage[] {
  const byStage = (id: StageId) => stepStage(id, task, readiness, syncItems);
  const quality = byStage('quality');
  return [
    byStage('demand'),
    byStage('planning'),
    byStage('engineering'),
    quality,
    byStage('pullRequest'),
    qaStage(task),
    deliveryStage(task, iterations, quality.steps.find((row) => row.id === 'evidence_consolidation')?.state === 'done')
  ];
}

/** A primeira etapa que ainda pede algo; `null` quando todas estão concluídas ou dispensadas. */
export function currentStage(stages: readonly CycleStage[]): CycleStage | null {
  return stages.find((stage) => stage.state !== 'done' && stage.state !== 'dismissed') ?? null;
}

/** Sem tarefa do ciclo não há dado nenhum: as sete etapas dizem isso, nenhuma finge estar pendente. */
export function emptyCycle(reason: string): CycleStage[] {
  return STAGE_ORDER.map((id) => ({
    id,
    title: STAGE_TITLE[id],
    state: 'no_data',
    headline: reason,
    reason: null,
    gaps: [],
    steps: [],
    evidence: [],
    next: 'Abra o pedido a partir da tarefa para ela entrar no ciclo.'
  }));
}

export function liveArtifact(
  task: PipelineTask,
  predicate: (artifact: PipelineArtifact) => boolean
): PipelineArtifact | null {
  return task.artifacts.findLast((artifact) => !artifact.superseded && predicate(artifact)) ?? null;
}

function noteOf(
  step: PipelineStep,
  artifact: PipelineArtifact | null,
  syncItems: readonly PipelineSyncItem[]
): string | null {
  if (artifact || step.state === 'done' || step.applicability === 'dismissed' || step.state === 'skipped') return null;
  const source = NO_SPOCK_SOURCE[step.id];
  if (source) return `Sem produtor no Spock: ${source}.`;
  const read = syncItems.find((item) => item.stepId === step.id && item.result === 'pending' && item.detail);
  return read?.detail ?? null;
}

function stepRow(
  task: PipelineTask,
  step: PipelineStep,
  readiness: readonly PipelineReadiness[],
  syncItems: readonly PipelineSyncItem[]
): StepRow {
  const artifact = liveArtifact(task, (item) => item.stepId === step.id && item.kind === step.output);
  const ready = readiness.find((item) => item.stepId === step.id);
  return {
    id: step.id,
    name: step.name,
    state: step.state,
    applicability: step.applicability,
    reason:
      step.state === 'skipped' || step.applicability === 'dismissed'
        ? (step.stateReason ?? step.applicabilityReason)
        : step.state === 'blocked' || step.state === 'failed'
          ? step.stateReason
          : null,
    feed: ready?.feed ?? null,
    basis: artifact ? artifact.basis : null,
    missing: ready ? ready.missing.slice(0, 3).map((gap) => gap.detail) : [],
    note: noteOf(step, artifact, syncItems)
  };
}

function evidenceOf(artifact: PipelineArtifact): StageEvidence {
  return {
    id: artifact.id,
    label: ARTIFACT_LABEL[artifact.kind] ?? artifact.kind,
    detail: factsText(artifact),
    basis: artifact.basis,
    by: artifact.registeredBy,
    at: artifact.registeredAt
  };
}

const VERDICT_TEXT: Record<string, string> = { approved: 'aprovada', rejected: 'reprovada' };
const GATES_TEXT: Record<string, string> = { passed: 'passaram', needs_input: 'faltam insumos', blocked: 'bloqueiam' };

const count = (value: string | undefined, one: string, many: string) => {
  if (value === undefined) return null;
  return `${value} ${value === '1' ? one : many}`;
};

/** Os fatos curtos do artefato em uma frase. Só o que o motor guardou: nada do conteúdo do ticket, do código ou da revisão. */
export function factsText(artifact: PipelineArtifact): string | null {
  const facts = artifact.facts;
  const parts: (string | null)[] = (() => {
    switch (artifact.kind) {
      case 'ticket_snapshot':
        return [
          count(facts.comments, 'comentário', 'comentários'),
          count(facts.attachments, 'anexo', 'anexos'),
          count(facts.subtasks, 'subtarefa', 'subtarefas')
        ];
      case 'context_package':
        return [
          count(facts.sources, 'fonte entregue', 'fontes entregues'),
          count(facts.omitted, 'item de fora', 'itens de fora'),
          facts.role ? `papel ${facts.role}` : null
        ];
      case 'review_report':
        return [
          facts.verdict ? `revisão ${VERDICT_TEXT[facts.verdict] ?? facts.verdict}` : null,
          count(facts.findings, 'achado', 'achados')
        ];
      case 'delivery_evaluation':
        return [
          facts.gates ? `gates: ${GATES_TEXT[facts.gates] ?? facts.gates}` : null,
          facts.freshness ? `leitura ${facts.freshness}` : null
        ];
      case 'pull_request':
        return [facts.state ? `estado ${facts.state}` : null, facts.draft === 'true' ? 'rascunho' : null];
      case 'task_environment':
        return [facts.state === 'ready' ? 'ambiente pronto' : null];
      case 'qa_handoff':
        return facts.frontend === 'false'
          ? ['a mudança não toca a interface']
          : [
              'a mudança toca a interface',
              count(facts.screens, 'tela', 'telas'),
              count(facts.scenarios, 'cenário', 'cenários')
            ];
      case 'plan_approval':
        return [facts.decision === 'approved' ? 'plano aprovado' : null];
      default:
        return Object.entries(facts)
          .slice(0, 3)
          .map(([key, value]) => `${key}: ${value}`);
    }
  })();
  const text = parts.filter((part): part is string => part !== null).join(', ');
  return text.length > 0 ? text : null;
}

function nameOf(task: PipelineTask, id: string): string {
  return task.steps.find((step) => step.id === id)?.name ?? id;
}

function stageOfStep(id: string): StageId | null {
  return STAGE_ORDER.find((stage) => STAGE_STEPS[stage].includes(id)) ?? null;
}

/** O que impede o passo de andar, na linguagem da tela: quem produz e o que ele espera. */
function gapText(task: PipelineTask, row: StepRow, readiness: readonly PipelineReadiness[]): string {
  if (row.state === 'blocked') return `${row.name}: bloqueado${row.reason ? ` (${row.reason})` : ''}.`;
  if (row.state === 'failed') return `${row.name}: falhou${row.reason ? ` (${row.reason})` : ''}.`;
  if (row.feed === NO_PRODUCER) return `${row.name}: ainda sem produtor no Spock; o passo não avança sozinho.`;
  const upstream = readiness.find((item) => item.stepId === row.id)?.missing.find((gap) => gap.kind === 'order');
  if (upstream) {
    const stage = stageOfStep(upstream.ref);
    return `${row.name}: espera o passo “${nameOf(task, upstream.ref)}”${stage ? ` (etapa ${STAGE_TITLE[stage]})` : ''}.`;
  }
  switch (row.feed) {
    case 'agent_declares':
      return `${row.name}: ${row.note ?? 'o agente ainda não registrou.'}`;
    case 'person_decides':
      return `${row.name}: espera a sua decisão.`;
    case 'spock_observes':
      return `${row.name}: ${row.note ?? 'o Spock ainda não achou o registro.'}`;
    default:
      return `${row.name}: ${STEP_STATE_LABEL[row.state].toLowerCase()}.`;
  }
}

function nextText(task: PipelineTask, row: StepRow, readiness: readonly PipelineReadiness[]): string {
  if (row.state === 'blocked' || row.state === 'failed')
    return `Veja o motivo em “${row.name}”; só uma decisão sua reabre o passo.`;
  if (row.feed === NO_PRODUCER)
    return `“${row.name}” não tem produtor: o ciclo só segue quando alguém o registrar fora do Spock.`;
  const upstream = readiness.find((item) => item.stepId === row.id)?.missing.find((gap) => gap.kind === 'order');
  if (upstream) return `Conclua antes “${nameOf(task, upstream.ref)}”.`;
  switch (row.feed) {
    case 'agent_declares':
      return `O agente precisa registrar “${row.name}” (ferramenta spock_task_register).`;
    case 'person_decides':
      return `Você precisa decidir “${row.name}”.`;
    case 'spock_observes':
      return `Atualize: o Spock lê o registro de “${row.name}” quando ele existir.`;
    default:
      return `Confira “${row.name}”.`;
  }
}

/** "1 de 1 passo obrigatório concluído": o singular acompanha o total, que é o que se lê por último. */
function progressText(done: number, total: number): string {
  return `${done} de ${total} ${total === 1 ? 'passo obrigatório concluído' : 'passos obrigatórios concluídos'}.`;
}

function stepStage(
  id: StageId,
  task: PipelineTask,
  readiness: readonly PipelineReadiness[],
  syncItems: readonly PipelineSyncItem[]
): CycleStage {
  const steps = STAGE_STEPS[id].flatMap((stepId) => {
    const step = task.steps.find((item) => item.id === stepId);
    return step ? [stepRow(task, step, readiness, syncItems)] : [];
  });
  const live = steps.filter((row) => row.applicability !== 'dismissed' && row.state !== 'skipped');
  const required = live.filter((row) => row.applicability === 'required');
  const unfinished = required.filter((row) => row.state !== 'done');
  const stepIds = new Set(STAGE_STEPS[id]);
  const evidence = task.artifacts
    .filter(
      (artifact) =>
        !artifact.superseded &&
        stepIds.has(artifact.stepId) &&
        !QA_KINDS.includes(artifact.kind) &&
        // `agent_handoff` e os de QA ficam presos ao passo da implementação, mas só o primeiro é desta etapa.
        (artifact.kind !== 'agent_handoff' || id === 'engineering')
    )
    .map(evidenceOf);

  const base = { id, title: STAGE_TITLE[id], steps, evidence };
  const done = required.length - unfinished.length;

  if (live.length === 0) {
    const reason = [...new Set(steps.map((row) => row.reason).filter((text): text is string => Boolean(text)))].join(
      ' '
    );
    return {
      ...base,
      state: 'dismissed',
      headline: 'Dispensada para esta tarefa.',
      reason: reason || 'Nenhum passo desta etapa se aplica.',
      gaps: [],
      next: 'Nada a fazer aqui.'
    };
  }
  if (required.length === 0) {
    const finished = live.every((row) => row.state === 'done');
    const started = live.some((row) => row.state === 'done' || row.state === 'running');
    if (!started)
      return {
        ...base,
        state: 'dismissed',
        headline: 'Opcional nesta tarefa: nada é exigido.',
        reason: 'Todos os passos desta etapa são opcionais para o tipo e o risco da tarefa.',
        gaps: [],
        next: 'Nada a fazer aqui.'
      };
    return {
      ...base,
      state: finished ? 'done' : 'in_progress',
      headline: 'Só passos opcionais; alguns já foram feitos.',
      reason: null,
      gaps: [],
      next: 'Nada é exigido aqui.'
    };
  }

  const failed = live.find((row) => row.state === 'failed');
  const blocked = live.find((row) => row.state === 'blocked');
  const first = failed ?? blocked ?? unfinished[0];
  const gaps = unfinished.map((row) => gapText(task, row, readiness));

  if (unfinished.length === 0)
    return {
      ...base,
      state: 'done',
      headline: progressText(required.length, required.length),
      reason: null,
      gaps: [],
      next: 'Nada a fazer aqui.'
    };
  const progress = progressText(done, required.length);
  const state: StageState = failed
    ? 'failed'
    : blocked
      ? 'blocked'
      : unfinished.every((row) => row.feed === NO_PRODUCER)
        ? 'no_data'
        : live.some((row) => row.state === 'done' || row.state === 'running')
          ? 'in_progress'
          : 'pending';
  const headline =
    state === 'no_data'
      ? `Falta só o que ninguém produz ainda: ${unfinished.map((row) => row.name).join(', ')}. ${progress}`
      : progress;
  return {
    ...base,
    state,
    headline,
    reason: null,
    gaps,
    next: first ? nextText(task, first, readiness) : 'Nada a fazer aqui.'
  };
}

function qaStage(task: PipelineTask): CycleStage {
  const handoff = liveArtifact(task, (artifact) => artifact.kind === 'qa_handoff');
  const report = liveArtifact(task, (artifact) => artifact.kind === 'qa_report');
  const implementation = task.steps.find((step) => step.id === 'implementation');
  const evidence = [handoff, report].flatMap((artifact) => (artifact ? [evidenceOf(artifact)] : []));
  const base = { id: 'qa' as const, title: STAGE_TITLE.qa, steps: [], evidence, gaps: [] as string[] };

  if (implementation?.applicability === 'dismissed')
    return {
      ...base,
      state: 'dismissed',
      headline: 'Dispensada para esta tarefa.',
      reason: implementation.applicabilityReason,
      next: 'Nada a fazer aqui.'
    };
  if (report)
    return {
      ...base,
      state: 'done',
      headline: 'O relatório do QA está ligado à tarefa. O veredito está no relatório, não nesta etapa.',
      reason: null,
      next: 'Abra o relatório na tela de Avaliações.'
    };
  if (handoff?.facts.frontend === 'false')
    return {
      ...base,
      state: 'dismissed',
      headline: 'A mudança não toca a interface.',
      reason: 'A passagem para o QA foi lida na worktree e não achou tela afetada.',
      next: 'Nada a fazer aqui.'
    };
  if (handoff)
    return {
      ...base,
      state: 'in_progress',
      headline:
        handoff.facts.ready === 'false'
          ? 'A passagem está pronta, mas o ambiente ainda não está.'
          : 'A passagem para o QA está pronta; falta rodar a avaliação e ligar o relatório.',
      reason: null,
      gaps: ['Relatório do QA: ainda não ligado à tarefa.'],
      next: 'Abra o QA com o ambiente e o rascunho do plano já preenchidos.'
    };
  if (implementation?.state !== 'done')
    return {
      ...base,
      state: 'pending',
      headline: 'Espera a implementação.',
      reason: null,
      gaps: ['Implementação: ainda não concluída.'],
      next: 'Quando a implementação existir, o Spock lê a worktree e prepara a passagem.'
    };
  return {
    ...base,
    state: 'no_data',
    headline: 'A passagem para o QA ainda não foi lida: não se sabe se a mudança toca a interface.',
    reason: null,
    gaps: ['Passagem para o QA: nunca lida nesta tarefa.'],
    next: 'Abra os detalhes desta etapa: o Spock lê a worktree e registra a passagem.'
  };
}

function deliveryStage(task: PipelineTask, iterations: IterationView | null, evaluationDone: boolean): CycleStage {
  const base = { id: 'delivery' as const, title: STAGE_TITLE.delivery, steps: [] as StepRow[], reason: null };
  if (iterations === null)
    return {
      ...base,
      state: 'no_data',
      headline: 'Não consegui ler as decisões desta tarefa agora.',
      gaps: [],
      evidence: [],
      next: 'Atualize a tela para tentar de novo.'
    };

  const evidence: StageEvidence[] = iterations.decisions.map((decision) => ({
    id: decision.id,
    label: `${DECISION_LABEL[decision.kind]} (iteração ${decision.iteration})`,
    detail: decision.reason || null,
    basis: 'declared',
    by: 'person',
    at: decision.at
  }));
  const last = iterations.decisions.at(-1);
  if (!last) {
    return {
      ...base,
      state: 'pending',
      headline: evaluationDone ? 'Espera a sua decisão sobre a avaliação.' : 'Espera a avaliação da entrega.',
      gaps: [
        evaluationDone ? 'Decisão da pessoa: ainda não registrada.' : 'Avaliação da entrega: ainda não concluída.'
      ],
      evidence,
      next: evaluationDone
        ? 'Decida: aprovar a avaliação do Spock, pedir alterações ou rejeitar.'
        : 'Conclua a Qualidade: sem avaliação não há o que aprovar.'
    };
  }
  if (iterations.exhausted)
    return {
      ...base,
      state: 'blocked',
      headline: `O limite de ${iterations.maxIterations} iterações foi atingido.`,
      gaps: ['O Spock não reabre sozinho de novo.'],
      evidence,
      next: 'Decida se assume à mão ou sobe o limite ao rejeitar.'
    };
  if (last.kind === 'approve_evaluation')
    return {
      ...base,
      state: 'done',
      headline: `Você aprovou a avaliação do Spock (iteração ${last.iteration}). O pull request e o merge seguem no provedor.`,
      gaps: [],
      evidence,
      next: 'Aprove o pull request e faça o merge no provedor, se for o caso.'
    };
  return {
    ...base,
    state: 'in_progress',
    headline: `${DECISION_LABEL[last.kind]} na iteração ${last.iteration}; os passos afetados foram reabertos.`,
    gaps: ['Os passos reabertos precisam ser refeitos e avaliados de novo.'],
    evidence,
    next: 'Acompanhe os passos reabertos nas etapas acima.'
  };
}
