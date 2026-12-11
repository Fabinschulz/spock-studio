import type { EngineClient } from '@/shared/api';
import {
  repositoryCleanupOutcomeResultSchema,
  repositoryCleanupPlanResultSchema,
  type CleanupOutcome,
  type CleanupPlan
} from '@/shared/schema';

/** Só lê: diz o que está abandonado e seguro de limpar, e o que fica e por quê. Não altera nada. */
export async function planCleanup(client: EngineClient, minIdleDays: number): Promise<CleanupPlan> {
  return (await client.request('repo.cleanup', { minIdleDays }, repositoryCleanupPlanResultSchema)).plan;
}

/**
 * Limpa só o que a pessoa escolheu. O motor reavalia cada item na hora e deixa o que mudou desde o plano, com o motivo; por
 * isso `minIdleDays` é o mesmo do plano que ela viu.
 */
export async function applyCleanup(
  client: EngineClient,
  chosen: { workspaces: readonly string[]; clones: readonly string[] },
  minIdleDays: number
): Promise<CleanupOutcome> {
  const params = { apply: true, minIdleDays, workspaces: chosen.workspaces, clones: chosen.clones };
  return (await client.request('repo.cleanup', params, repositoryCleanupOutcomeResultSchema)).outcome;
}
