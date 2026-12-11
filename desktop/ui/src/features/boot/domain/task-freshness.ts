import type { ProjectIntegration } from '@/shared/schema';

/** Passado esse tempo desde a leitura mais antiga, abrir a lista sincroniza as fontes antes de mostrar. */
export const TASK_MAX_AGE_MS = 10 * 60_000;

/** As fontes que trazem tarefas (issues). Pull request não entra na lista, então sua sincronização não importa aqui. */
export const taskSources = (integrations: readonly ProjectIntegration[]): ProjectIntegration[] =>
  integrations.filter((integration) => integration.scope.dataKinds.includes('issues'));

/**
 * A lista só é tão nova quanto a fonte mais velha. Nulo quando não há fonte ou quando alguma nunca sincronizou: sem data
 * confiável, a tela não diz "atualizado".
 */
export function oldestSyncedAt(sources: readonly ProjectIntegration[]): string | null {
  if (sources.length === 0) return null;
  let oldest: { iso: string; ms: number } | null = null;
  for (const source of sources) {
    const iso = source.items.lastSyncedAt;
    const ms = iso === null ? Number.NaN : Date.parse(iso);
    if (Number.isNaN(ms)) return null;
    if (oldest === null || ms < oldest.ms) oldest = { iso: iso as string, ms };
  }
  return oldest?.iso ?? null;
}

/**
 * Vale sincronizar sozinho quando há fonte conectada e a leitura mais antiga passou do prazo (ou nunca houve). Fonte
 * desconectada não entra: sincronizar só falharia a cada visita. Uma sincronização já em curso é esperada, não repetida.
 */
export function needsSync(sources: readonly ProjectIntegration[], now: number): boolean {
  const live = sources.filter((source) => source.connectionStatus === 'connected');
  if (live.length === 0 || live.some((source) => source.syncing)) return false;
  const at = oldestSyncedAt(live);
  return at === null || now - Date.parse(at) > TASK_MAX_AGE_MS;
}
