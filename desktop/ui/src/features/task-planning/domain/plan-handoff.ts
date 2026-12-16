import type { OpenWorkItem, PlanContent } from '@/shared/schema';

/**
 * A primeira chave do cronograma (ou da 1ª fase / seleção): o próximo trabalho concreto depois de aprovar o plano.
 * Só usa o que o motor já calculou; não inventa ordem.
 */
export function firstScheduleKey(content: PlanContent): string | null {
  return content.schedule.steps[0]?.items[0] ?? content.phases[0]?.items[0] ?? content.selection[0] ?? null;
}

/** A tarefa aberta correspondente à 1ª etapa, na seleção atual. Sem match, não há handoff de pedido. */
export function firstScheduleWorkItem(content: PlanContent, selected: readonly OpenWorkItem[]): OpenWorkItem | null {
  const key = firstScheduleKey(content);
  if (!key) return null;
  return selected.find((item) => item.key === key) ?? null;
}

/** As tarefas do plano na ordem em que o motor as pôs para rodar, sem repetir: cronograma, depois fases, depois a seleção. */
export function scheduleKeys(content: PlanContent): string[] {
  const ordered = [
    ...content.schedule.steps.flatMap((step) => step.items),
    ...content.phases.flatMap((phase) => phase.items),
    ...content.selection
  ];
  return [...new Set(ordered)];
}
