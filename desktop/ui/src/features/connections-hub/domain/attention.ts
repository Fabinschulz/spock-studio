import { buildEntries, type HubSources } from './hub-entry';
import { countByStatus } from './hub-filter';

/** A mesma conta do grupo "Precisam de atenção" da Visão geral: quem lê a barra de status vê o mesmo número da tela. */
export function attentionCount(sources: HubSources, now: Date): number {
  return countByStatus(buildEntries(sources, now)).attention;
}

export function attentionLabel(count: number): string {
  return count === 1 ? '1 conexão precisa de atenção' : `${count} conexões precisam de atenção`;
}
