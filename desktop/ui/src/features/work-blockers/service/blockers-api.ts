import type { EngineClient } from '@/shared/api';
import { blockerReportSchema, type BlockerReport } from '@/shared/schema';

/** Investiga o que bloqueia o trabalho agora. Só leitura: o motor lê o git, o que o GitHub e o Jira já sincronizaram e os documentos do projeto. */
export function readBlockers(client: EngineClient, projectId: string): Promise<BlockerReport> {
  return client.request('engineering.blockers', { projectId }, blockerReportSchema);
}
