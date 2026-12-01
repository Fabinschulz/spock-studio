import type { IacListedOperation, ProjectModernization, RunItem } from '@/shared/schema';
import { executionPath, pathTo } from '@/shared/routing';
import { plural, runKindLabel } from '@/shared/utils';

import type { ReviewItem, ReviewProject } from './review-item';

/** Os dois estados em que uma execução parou à espera da pessoa. */
export const REVIEW_RUN_STATES = ['awaiting_approval', 'requires_intervention'] as const;

const RUN_NOTE: Record<(typeof REVIEW_RUN_STATES)[number], string> = {
  awaiting_approval: 'Espera a sua aprovação',
  requires_intervention: 'Precisa de uma decisão sua para seguir'
};

const isReviewRunState = (state: string): state is (typeof REVIEW_RUN_STATES)[number] =>
  (REVIEW_RUN_STATES as readonly string[]).includes(state);

/** Antes do que só espera aprovação vem o que travou; dentro de cada um, o mais antigo primeiro e o sem data por último. */
export function orderItems(items: readonly ReviewItem[]): ReviewItem[] {
  const time = (item: ReviewItem) => (item.since === null ? Number.POSITIVE_INFINITY : Date.parse(item.since));
  return [...items].sort((a, b) => {
    if (a.urgent !== b.urgent) return a.urgent ? -1 : 1;
    const byAge = time(a) - time(b);
    if (byAge !== 0 && !Number.isNaN(byAge)) return byAge;
    return a.title.localeCompare(b.title, 'pt-BR');
  });
}

/** Um diário "running" interrompido por uma queda já não espera ninguém, e uma execução em outro estado não é daqui. */
export function runReviewItems(runs: readonly RunItem[]): ReviewItem[] {
  return orderItems(
    runs.flatMap((run): ReviewItem[] => {
      if (run.interrupted || !isReviewRunState(run.state)) return [];
      return [
        {
          id: `run:${run.runId}`,
          source: 'runs',
          projectId: run.projectId,
          projectName: run.projectName,
          title: runKindLabel(run.kind),
          note: RUN_NOTE[run.state],
          since: run.startedAt,
          href: executionPath(run.runId),
          urgent: run.state === 'requires_intervention'
        }
      ];
    })
  );
}

/**
 * Só um plano que o Spock conferiu aceita decisão; sem isso a tela de decisão nem mostra os botões, e listar o passo
 * aqui prometeria uma ação que não existe.
 */
export function modernizationReviewItems(modernization: ProjectModernization, project: ReviewProject): ReviewItem[] {
  const { plan } = modernization;
  if (plan === null || !plan.valid) return [];
  const states = new Map(modernization.steps.map((state) => [state.stepId, state]));

  return orderItems(
    plan.steps.flatMap((step): ReviewItem[] => {
      const state = states.get(step.id);
      const status = state?.status ?? 'pending';
      if (status === 'approved' || status === 'rejected') return [];
      return [
        {
          id: `modernization:${project.projectId}:${step.id}`,
          source: 'modernization',
          projectId: project.projectId,
          projectName: project.displayName,
          title: `${step.id} · ${step.title}`,
          note: status === 'changed' ? 'O passo mudou depois da sua decisão' : 'Espera a sua decisão',
          since: state?.recordedAt ?? null,
          href: pathTo('projectArchitecture'),
          urgent: false
        }
      ];
    })
  );
}

const folderLabel = (folder: string | null) => (folder === null ? null : `pasta ${folder || 'raiz'}`);

/** O motor só anuncia `applyRequirements` para o plano que pode ser aplicado agora: no prazo, o mais recente, ainda não aplicado. */
export function infrastructureReviewItems(
  operations: readonly IacListedOperation[],
  project: ReviewProject
): ReviewItem[] {
  return orderItems(
    operations.flatMap((operation): ReviewItem[] => {
      const { applyRequirements } = operation;
      if (applyRequirements === null) return [];
      const where = [folderLabel(operation.folder), operation.workspace ? `ambiente ${operation.workspace}` : null]
        .filter(Boolean)
        .join(' · ');
      const { destructive } = applyRequirements;
      return [
        {
          id: `infrastructure:${operation.id}`,
          source: 'infrastructure',
          projectId: project.projectId,
          projectName: project.displayName,
          title: where ? `Plano de infraestrutura · ${where}` : 'Plano de infraestrutura',
          note:
            destructive > 0
              ? `Espera a sua aprovação para aplicar · destrói ${plural(destructive, 'recurso', 'recursos')}`
              : 'Espera a sua aprovação para aplicar',
          since: operation.finishedAt,
          href: pathTo('infrastructure'),
          urgent: false
        }
      ];
    })
  );
}
