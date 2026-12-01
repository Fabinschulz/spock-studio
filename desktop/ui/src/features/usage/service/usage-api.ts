import type { EngineClient } from '@/shared/api';
import { runUsageSchema, type RunUsage } from '@/shared/schema';

import type { UsageRange } from '../domain/usage-period';

export interface UsageQuery {
  /** `null` são todos os projetos autorizados. */
  projectId: string | null;
  range: UsageRange;
}

/** Só lê o diário de execuções: o motor recusa projeto não autorizado e data que não é data. */
export function readUsage(client: EngineClient, { projectId, range }: UsageQuery): Promise<RunUsage> {
  const params: Record<string, unknown> = { ...range };
  if (projectId !== null) params.projectId = projectId;
  return client.request('run.usage', params, runUsageSchema);
}
