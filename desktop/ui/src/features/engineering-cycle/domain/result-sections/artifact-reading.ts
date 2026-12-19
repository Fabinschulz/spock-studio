import type { DeliveryEvaluation } from '@/shared/schema';
import type { PipelineArtifact, PipelineTask } from '@/shared/schema/pipeline';

import { indicator, type Indicator, type Origin, type Reading } from '../delivery-result-types';

/**
 * O que o painel de resultado lê dos artefatos do ciclo: mudança, impacto, testes, revisão, juízes, evals, contexto, conhecimento e PR.
 * O artefato guarda só tipo, hash e fatos curtos; por isso aqui há contagens, e nomes de arquivo só vêm da avaliação da entrega.
 * Este módulo reúne o que todas as seções leem do mesmo jeito.
 */
export type Evaluation = Reading<DeliveryEvaluation>;

export const originOf = (artifact: PipelineArtifact): Origin => artifact.basis;

export const NOT_CONFIRMED = 'Declarado pelo agente, não conferido pelo Spock.';

/** O passo dispensado para a tarefa vira "Não se aplica", nunca "Não executado". */
function dismissed(task: PipelineTask, stepId: string): boolean {
  const step = task.steps.find((item) => item.id === stepId);
  return step !== undefined && (step.applicability === 'dismissed' || step.state === 'skipped');
}

/** O indicador de um passo sem artefato: dispensado, ou nada registrado (`fallback` diz qual das duas faltas é). */
export function absent(
  task: PipelineTask,
  stepId: string,
  spec: { id: string; label: string; help: string; fallback: 'not_run' | 'no_data'; note: string }
): Indicator {
  if (dismissed(task, stepId))
    return indicator({
      id: spec.id,
      label: spec.label,
      value: 'Não se aplica',
      origin: 'not_applicable',
      help: spec.help,
      note: 'O passo foi dispensado para esta tarefa.'
    });
  return indicator({
    id: spec.id,
    label: spec.label,
    value: spec.fallback === 'not_run' ? 'Não executado' : 'Sem dado',
    origin: spec.fallback,
    help: spec.help,
    note: spec.note
  });
}
