import { runningOn, useAction, useReturnFocus } from '@/shared/hooks';
import { useOAuthLogin } from '../hooks/use-oauth-login';
import type { Connection, ConnectionReach, IntegrationCatalog } from '@/shared/schema';
import { useMemo, useState } from 'react';

import { EmptyState, FilterChip, FilterChipRow, FilterToolbar, PageSection, SearchField } from '@/shared/components';
import { viewCatalog, type CatalogFilter } from '../domain/catalog-view';
import styles from '../integrations-page.module.scss';
import type { IntegrationApi } from '../service/integration-api';
import { AvailableServiceCard } from './available-service-card';
import { ConnectionForm } from './connection-form';
import { Feedback } from './feedback';
import { IntegrationCard } from './integration-card';

interface ConnectionsSectionProps {
  api: IntegrationApi;
  catalog: IntegrationCatalog;
  connections: Connection[];
  /** Nulo quando o motor não conseguiu ler o resumo das conexões. */
  reach: ConnectionReach[] | null;
  /** O projeto aberto, para os vínculos dele virem primeiro em cada cartão. */
  projectId: string | null;
  /** Pede à seção do projeto que leve a pessoa ao vínculo desta conexão. */
  onManageLinks: (connectionId: string) => void;
  onChanged: () => void;
}

const FILTERS: readonly { id: CatalogFilter; label: string }[] = [
  { id: 'todas', label: 'Todas' },
  { id: 'conectadas', label: 'Conectadas' },
  { id: 'disponiveis', label: 'Disponíveis' },
  { id: 'atencao', label: 'Requer atenção' }
];

export function ConnectionsSection({
  api,
  catalog,
  connections,
  reach,
  projectId,
  onManageLinks,
  onChanged
}: ConnectionsSectionProps) {
  const action = useAction(onChanged);
  const { busy, error, notice, running } = action;
  const [adding, setAdding] = useState<string | null>(null);
  // O login termina por um aviso do motor, não pela resposta do pedido: o formulário fecha e o cartão ganha a mensagem. O texto
  // sai da conexão já relida, que é quem sabe a conta com que a pessoa entrou.
  const [signedIn, setSignedIn] = useState<{ connectionId: string; again: boolean } | null>(null);
  const oauth = useOAuthLogin(api, (completed) => {
    setAdding(null);
    if (completed.connectionId !== null) {
      setSignedIn({
        connectionId: completed.connectionId,
        again: connections.some((c) => c.id === completed.connectionId)
      });
    }
    onChanged();
  });
  const run: typeof action.run = (...args) => {
    setSignedIn(null);
    return action.run(...args);
  };
  const signedInNotice = (connection: Connection): string | null =>
    signedIn?.connectionId === connection.id
      ? signedIn.again
        ? `${connection.name}: entrou de novo como ${connection.account}.`
        : `${connection.name} conectada como ${connection.account}.`
      : null;
  const [search, setSearch] = useState('');
  const [filter, setFilter] = useState<CatalogFilter>('todas');
  const triggerRef = useReturnFocus(adding);
  const addingConnector = catalog.connectors.find((connector) => connector.provider === adding);
  // A mensagem vai para o cartão da conexão que agiu; se o cartão já não existe (removida) ou a ação não é de um cartão
  // (conectar), fica na seção.
  const rowOwnsNotice = notice?.target !== undefined && connections.some((entry) => entry.id === notice.target);

  const view = useMemo(
    () => viewCatalog(catalog.connectors, connections, search, filter),
    [catalog.connectors, connections, search, filter]
  );
  const showConnected = filter !== 'disponiveis';
  const showAvailable = filter === 'todas' || filter === 'disponiveis';
  const searching = search.trim().length > 0;

  return (
    <>
      <FilterToolbar
        layout="inline"
        search={
          <SearchField
            density="compact"
            label="Buscar integração"
            placeholder="Buscar integração"
            value={search}
            onChange={(event) => setSearch(event.target.value)}
          />
        }
      >
        <FilterChipRow aria-label="Filtrar integrações">
          {FILTERS.map(({ id, label }) => (
            <FilterChip
              key={id}
              label={`${label} (${view.counts[id]})`}
              selected={filter === id}
              onClick={() => setFilter(id)}
            />
          ))}
        </FilterChipRow>
      </FilterToolbar>

      {notice && !rowOwnsNotice ? <Feedback kind="success">{notice.text}</Feedback> : null}
      {error && !addingConnector ? <Feedback kind="error">{error}</Feedback> : null}

      {showConnected ? (
        <PageSection
          title="Integrações conectadas"
          description="Credencial de uma conta. O acesso aos dados fica no vínculo do projeto."
        >
          {view.connected.length === 0 ? (
            <EmptyState>
              {connections.length === 0
                ? 'Nenhuma integração conectada ainda. Escolha um serviço abaixo: o Spock explica como obter a credencial e guarda tudo só neste computador.'
                : searching
                  ? 'Nenhuma integração conectada corresponde à busca.'
                  : 'Nenhuma integração conectada corresponde ao filtro.'}
            </EmptyState>
          ) : (
            <ul className={styles.connectedGrid} aria-label="Integrações conectadas">
              {view.connected.map((connection) => (
                <IntegrationCard
                  key={connection.id}
                  connection={connection}
                  connector={catalog.connectors.find((connector) => connector.provider === connection.provider)}
                  reach={reach === null ? null : (reach.find((entry) => entry.connectionId === connection.id) ?? null)}
                  projectId={projectId}
                  busy={busy}
                  running={runningOn(running, connection.id)}
                  // O login só termina depois de qualquer ação anterior, e `run` apaga `signedIn`: se ele existe, é o mais novo.
                  notice={signedInNotice(connection) ?? (notice?.target === connection.id ? notice.text : null)}
                  oauth={oauth.state}
                  onReauth={() => void oauth.begin({ provider: connection.provider, connectionId: connection.id })}
                  onCancelReauth={() => void oauth.cancel()}
                  onManageLinks={() => onManageLinks(connection.id)}
                  onTest={() =>
                    void run(() => api.test(connection.id), 'Não foi possível testar a conexão.', {
                      name: 'test',
                      target: connection.id,
                      // O motor não falha quando o provedor recusa: marca a conexão com erro. Só um "conectada" é sucesso.
                      success: (tested) =>
                        tested.status === 'connected' ? `${connection.name}: o provedor aceitou a credencial.` : null
                    })
                  }
                  onRotate={(secret) =>
                    run(() => api.rotate(connection.id, secret), 'Não foi possível atualizar a credencial.', {
                      name: 'rotate',
                      target: connection.id,
                      success: () =>
                        connection.credentialSource === 'cli'
                          ? `${connection.name}: o login do gh foi lido de novo e o provedor o aceitou.`
                          : `Credencial de ${connection.name} atualizada.`
                    })
                  }
                  onDisconnect={() =>
                    void run(() => api.disconnect(connection.id), 'Não foi possível desconectar.', {
                      name: 'disconnect',
                      target: connection.id,
                      success: () =>
                        connection.credentialSource === 'cli'
                          ? `${connection.name} desconectada: o Spock não usa mais o login do gh.`
                          : connection.credentialSource === 'oauth'
                            ? `${connection.name} desconectada: a autorização foi revogada no provedor e apagada deste computador.`
                            : `${connection.name} desconectada: a credencial foi apagada deste computador.`
                    })
                  }
                  onRemove={() =>
                    void run(() => api.remove(connection.id), 'Não foi possível remover a conexão.', {
                      success: () =>
                        connection.credentialSource === 'cli'
                          ? `${connection.name} removida.`
                          : connection.credentialSource === 'oauth'
                            ? `${connection.name} removida: a autorização foi revogada no provedor e apagada deste computador.`
                            : `${connection.name} removida: a credencial foi apagada deste computador.`
                    })
                  }
                />
              ))}
            </ul>
          )}
        </PageSection>
      ) : null}

      {addingConnector ? (
        <ConnectionForm
          key={addingConnector.provider}
          connector={addingConnector}
          busy={busy}
          error={error}
          oauth={oauth.state}
          onOAuthBegin={(input) => void oauth.begin(input)}
          onOAuthCancel={() => void oauth.cancel()}
          onCancel={() => setAdding(null)}
          onSubmit={(input) =>
            void run(() => api.connect(input), 'Não foi possível conectar.', {
              success: (connected) => `${connected.name} conectada como ${connected.account}.`
            }).then((ok) => {
              if (ok) setAdding(null);
            })
          }
        />
      ) : showAvailable ? (
        <PageSection
          title="Serviços disponíveis"
          description="Ferramentas que o Spock sabe conectar e que ainda não estão conectadas."
        >
          {view.available.length === 0 ? (
            <EmptyState>
              {searching
                ? 'Nenhum serviço disponível corresponde à busca.'
                : view.counts.disponiveis === 0
                  ? 'Todos os serviços que o Spock conhece já estão conectados.'
                  : 'Nenhum serviço disponível corresponde ao filtro.'}
            </EmptyState>
          ) : (
            <ul className={styles.cards} aria-label="Ferramentas que você pode conectar">
              {view.available.map((connector) => (
                <li key={connector.provider}>
                  <AvailableServiceCard
                    connector={connector}
                    vaultAvailable={catalog.vaultAvailable}
                    busy={busy}
                    buttonRef={triggerRef(connector.provider)}
                    onConnect={() => setAdding(connector.provider)}
                  />
                </li>
              ))}
            </ul>
          )}
        </PageSection>
      ) : null}
    </>
  );
}
