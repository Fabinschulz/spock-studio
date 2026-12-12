import type { EngineClient } from '@/shared/api';
import { preflightResultSchema, type PreflightPurpose, type PreflightReport } from '@/shared/schema';

/** Confere, só lendo nos provedores, o que o propósito pedido exige. Nada é escrito no Jira nem no GitHub por este método. */
export async function readPreflight(
  client: EngineClient,
  ref: { projectId: string; purposes: readonly PreflightPurpose[]; key?: string | null }
): Promise<PreflightReport> {
  const params = {
    projectId: ref.projectId,
    purposes: [...ref.purposes],
    ...(ref.key ? { key: ref.key } : {})
  };
  return (await client.request('integration.preflight', params, preflightResultSchema)).preflight;
}
