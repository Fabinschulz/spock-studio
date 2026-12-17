import { taskKindLabel } from '@/features/timeline';
import type { ContextDelivery, DeliveryEvaluation } from '@/shared/schema';
import type { PipelineTask } from '@/shared/schema/pipeline';

import { currentStage, type CycleStage } from './cycle-stages';
import {
  changeReadingIsStale,
  changesSection,
  intelligenceSection,
  pullRequestSection,
  qualitySection
} from './delivery-result-artifacts';
import { confidenceSection, coverageSection, planIndicator, riskLists } from './delivery-result-evaluation';
import {
  factCount,
  indicator,
  meaning,
  plural,
  section,
  type DeliveryResultModel,
  type DetailList,
  type Indicator,
  type Reading,
  type ResultSection,
  type ResultSummary
} from './delivery-result-types';
import { stepProgress } from './execution-panel';

export interface DeliveryResultInput {
  task: PipelineTask;
  stages: readonly CycleStage[];
  /** O título da tarefa, quando quem chama o sabe; o ciclo guarda só a chave. */
  title?: string | null;
  /** A avaliação da entrega: `absent` quando a tarefa não tem revisão de código registrada. */
  evaluation: Reading<DeliveryEvaluation>;
  /** O registro da entrega de contexto, só para dizer por que cada item ficou de fora. */
  context: Reading<ContextDelivery>;
}

/** Os artefatos que tornam o resultado algo a mostrar: sem nenhum deles, o ciclo ainda não produziu mudança nem avaliação. */
const RESULT_KINDS: readonly string[] = [
  'change_set',
  'test_report',
  'review_report',
  'judge_verdict',
  'eval_report',
  'delivery_evaluation',
  'pull_request'
];

export function hasResult(task: PipelineTask): boolean {
  return (
    task.status === 'done' ||
    task.pullRequest !== null ||
    task.artifacts.some((artifact) => !artifact.superseded && RESULT_KINDS.includes(artifact.kind))
  );
}

/** Qual artefato guarda a revisão que a avaliação lê; sem ele não há o que avaliar. */
export function reviewIdOf(task: PipelineTask): string | null {
  return task.artifacts.findLast((artifact) => artifact.kind === 'review_report' && !artifact.superseded)?.ref ?? null;
}

/** A entrega de contexto que o pacote de contexto da tarefa registrou; sem ela os motivos dos itens de fora não existem. */
export function contextDeliveryIdOf(task: PipelineTask): string | null {
  return (
    task.artifacts.findLast((artifact) => artifact.kind === 'context_package' && !artifact.superseded)?.ref ?? null
  );
}

const PENDING_LIMIT = 10;

function summaryOf(task: PipelineTask, stages: readonly CycleStage[], title: string | null | undefined): ResultSummary {
  const progress = stepProgress(task);
  const change = task.artifacts.findLast((artifact) => artifact.kind === 'change_set' && !artifact.superseded);
  const files = change ? factCount(change.facts, 'committed') : null;
  const done = [
    `${progress.done} de ${progress.total} passos obrigatórios do ciclo concluídos`,
    files === null
      ? null
      : `${plural(files, 'arquivo alterado', 'arquivos alterados')} em commits${changeReadingIsStale(task) ? ' (leitura anterior ao pull request)' : ''}`,
    task.pullRequest ? `pull request #${task.pullRequest.number} ligado` : null
  ].filter((part): part is string => part !== null);
  const current = currentStage(stages);
  return {
    request: `${task.key}${title ? `: ${title}` : ''} (${taskKindLabel(task.classification.kind)})`,
    done: `${done.join('; ')}.`,
    outcome: current
      ? `Em andamento: ${current.title}. ${current.headline}`
      : (stages.find((stage) => stage.id === 'delivery')?.headline ??
        'Todas as etapas estão concluídas ou dispensadas.')
  };
}

function progressSection(task: PipelineTask, evaluation: Reading<DeliveryEvaluation>): ResultSection {
  const progress = stepProgress(task);
  const steps: Indicator =
    progress.total === 0
      ? indicator({
          id: 'steps',
          label: 'Passos obrigatórios concluídos',
          value: 'Sem dado',
          origin: 'no_data',
          help: meaning(
            'Quantos passos do ciclo o motor marcou como feitos.',
            'sem passos registrados não há o que contar.'
          )
        })
      : indicator({
          id: 'steps',
          label: 'Passos obrigatórios concluídos',
          value: `${progress.done} de ${progress.total} passos`,
          origin: 'observed',
          help: meaning(
            'Quantos passos obrigatórios do ciclo o motor marcou como feitos; opcionais e dispensados não entram.',
            'mede passos, não esforço nem o quanto do pedido foi resolvido: cada passo pesa diferente.'
          )
        });
  return section('progress', 'Progresso', 'Quanto do trabalho foi concluído.', [steps, planIndicator(evaluation)]);
}

function pendingLists(stages: readonly CycleStage[]): DetailList {
  const items = stages
    .filter((stage) => stage.state !== 'done' && stage.state !== 'dismissed')
    .flatMap((stage) => stage.gaps.map((gap) => `${stage.title}: ${gap}`));
  const shown = items.slice(0, PENDING_LIMIT);
  if (items.length > PENDING_LIMIT) shown.push(`… e mais ${items.length - PENDING_LIMIT}.`);
  return { id: 'pending', title: 'Pendências do ciclo', items: shown };
}

function risksSection(
  task: PipelineTask,
  stages: readonly CycleStage[],
  evaluation: Reading<DeliveryEvaluation>
): ResultSection {
  const fromEvaluation = riskLists(evaluation);
  const pending = pendingLists(stages);
  const open = stages
    .filter((stage) => stage.state !== 'done' && stage.state !== 'dismissed')
    .reduce((total, stage) => total + stage.gaps.length, 0);
  const stopped = task.steps.filter(
    (step) => step.applicability !== 'dismissed' && (step.state === 'failed' || step.state === 'blocked')
  );
  const indicators = [
    ...fromEvaluation.indicators,
    indicator({
      id: 'pending',
      label: 'Pendências do ciclo',
      value: open === 0 ? 'Nenhuma' : plural(open, 'pendência', 'pendências'),
      origin: 'observed',
      polarity: open === 0 ? 'neutral' : 'attention',
      help: meaning(
        'O que as etapas ainda esperam, como o motor registrou.',
        'lista o que falta no ciclo, não o que pode dar errado no código.'
      )
    })
  ];
  if (stopped.length > 0)
    indicators.push(
      indicator({
        id: 'stopped',
        label: 'Passos parados',
        value: plural(stopped.length, 'passo falhou ou está bloqueado', 'passos falharam ou estão bloqueados'),
        origin: 'observed',
        polarity: 'bad',
        help: meaning('Passos que o motor marcou como falhos ou bloqueados.', 'o motivo é o que o motor registrou.')
      })
    );
  return section('risks', 'Riscos', 'Problemas conhecidos e pontos que não foram verificados.', indicators, [
    ...fromEvaluation.lists,
    pending,
    {
      id: 'stopped-list',
      title: 'Passos parados',
      items: stopped.map((step) => `${step.name}: ${step.stateReason ?? 'sem motivo registrado'}`)
    }
  ]);
}

/**
 * O resultado da tarefa, em seções separadas: nada se soma numa nota. Cada indicador diz de onde veio (visto pelo Spock, declarado pelo
 * agente, não executado, não se aplica) e o que ele não prova; o que o motor não tem fica "Sem dado".
 */
export function deriveDeliveryResult({
  task,
  stages,
  title,
  evaluation,
  context
}: DeliveryResultInput): DeliveryResultModel {
  return {
    visible: hasResult(task),
    summary: summaryOf(task, stages, title),
    sections: [
      changesSection(task, evaluation),
      progressSection(task, evaluation),
      coverageSection(evaluation),
      qualitySection(task, evaluation),
      intelligenceSection(task, evaluation, context),
      confidenceSection(evaluation),
      risksSection(task, stages, evaluation),
      pullRequestSection(task)
    ]
  };
}
