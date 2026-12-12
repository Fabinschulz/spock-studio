import type { EngineClient } from '@/shared/api';
import { planningOutcomeResultSchema, planningPlanResultSchema, planningVersionsResultSchema } from '@/shared/schema';

import type { PlanInputItem } from '../domain/plan-input';

/**
 * O planejamento de várias tarefas (`planning.*`): quem calcula é o motor, sem modelo. A tela só manda a seleção já lida do tracker e
 * mostra o plano; analisar, ajustar e aprovar nunca escrevem no Jira nem iniciam agente.
 */
export function createPlanningApi(client: EngineClient) {
  return {
    /** Grava a versão 1 (ou devolve a que já existe para a mesma entrada: `created` falso). */
    analyze: (projectId: string, items: readonly PlanInputItem[]) =>
      client.request('planning.analyze', { projectId, items }, planningOutcomeResultSchema),
    /** Acrescenta e/ou tira tarefas partindo da versão que a tela está mostrando; a anterior fica como substituída. */
    adjust: (
      projectId: string,
      planId: string,
      baseVersion: number,
      change: { add?: readonly PlanInputItem[]; remove?: readonly string[] }
    ) =>
      client.request(
        'planning.adjust',
        {
          projectId,
          planId,
          baseVersion,
          ...(change.add?.length ? { add: change.add } : {}),
          ...(change.remove?.length ? { remove: change.remove } : {})
        },
        planningOutcomeResultSchema
      ),
    /** A aprovação vale para o hash do conteúdo que a pessoa viu: o motor recusa se ele mudou. */
    approve: (projectId: string, planId: string, version: number, contentHash: string) =>
      client.request('planning.approve', { projectId, planId, version, contentHash }, planningPlanResultSchema),
    versions: (projectId: string, planId: string) =>
      client.request('planning.versions', { projectId, planId }, planningVersionsResultSchema)
  };
}

export type PlanningApi = ReturnType<typeof createPlanningApi>;
