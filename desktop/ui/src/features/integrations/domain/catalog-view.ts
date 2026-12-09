import type { Connection, Connector } from '@/shared/schema';

export type CatalogFilter = 'todas' | 'conectadas' | 'disponiveis' | 'atencao';

/** Uma conexão que já foi feita e funciona. Sem credencial, o serviço volta a ser oferecido para conectar. */
export function isActive(connection: Connection): boolean {
  return connection.status !== 'disconnected';
}

/** Com erro ou sem credencial: o que pede uma ação de quem usa. */
export function needsAttention(connection: Connection): boolean {
  return connection.status !== 'connected';
}

export interface CatalogView {
  connected: Connection[];
  available: Connector[];
  counts: Record<CatalogFilter, number>;
}

/**
 * Divide o que existe entre "conectado" e "disponível" e aplica a busca e o filtro. Os números dos filtros não dependem
 * da busca nem do filtro escolhido: dizem o que há, para a pessoa saber o que cada chip traria.
 */
export function viewCatalog(
  connectors: readonly Connector[],
  connections: readonly Connection[],
  search: string,
  filter: CatalogFilter
): CatalogView {
  const connectedProviders = new Set(connections.filter(isActive).map((connection) => connection.provider));
  const everyAvailable = connectors.filter((connector) => !connectedProviders.has(connector.provider));
  const nameOf = (provider: string) =>
    connectors.find((connector) => connector.provider === provider)?.name ?? provider;

  const needle = search.trim().toLowerCase();
  const matchesConnection = (connection: Connection) =>
    needle.length === 0 ||
    [connection.name, connection.account, connection.provider, nameOf(connection.provider)].some((text) =>
      text.toLowerCase().includes(needle)
    );
  const matchesConnector = (connector: Connector) =>
    needle.length === 0 || connector.name.toLowerCase().includes(needle) || connector.provider.includes(needle);

  const showConnected = filter !== 'disponiveis';
  const showAvailable = filter === 'todas' || filter === 'disponiveis';
  return {
    connected: showConnected
      ? connections.filter(
          (connection) => matchesConnection(connection) && (filter !== 'atencao' || needsAttention(connection))
        )
      : [],
    available: showAvailable ? everyAvailable.filter(matchesConnector) : [],
    counts: {
      todas: connections.length + everyAvailable.length,
      conectadas: connections.length,
      disponiveis: everyAvailable.length,
      atencao: connections.filter(needsAttention).length
    }
  };
}

/** Em "dono/repositório" o dono é a parte antes da barra; um recurso sem barra fica inteiro como nome. */
export function splitResource(resource: string): { owner: string | null; name: string } {
  const slash = resource.indexOf('/');
  if (slash <= 0 || slash === resource.length - 1) return { owner: null, name: resource };
  return { owner: resource.slice(0, slash), name: resource.slice(slash + 1) };
}
