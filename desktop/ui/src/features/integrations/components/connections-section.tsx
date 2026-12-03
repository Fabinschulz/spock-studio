import { runningOn, useAction, useReturnFocus } from '@/shared/hooks';
import type { Connection, ConnectionReach, IntegrationCatalog } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useState } from 'react';

import { CatalogCard, EmptyState, ErrorState, PageSection, SuccessState } from '@/shared/components';
import styles from '../integrations-page.module.scss';
import type { IntegrationApi } from '../service/integration-api';
import { guideFor } from '../domain/connector-guide';
import { ConnectionForm } from './connection-form';
import { ConnectionRow } from './connection-row';

interface ConnectionsSectionProps {
  api: IntegrationApi;
  catalog: IntegrationCatalog;
  connections: Connection[];
  /** Nulo quando o motor não conseguiu ler o resumo das conexões. */
  reach: ConnectionReach[] | null;
  onChanged: () => void;
}

export function ConnectionsSection({ api, catalog, connections, reach, onChanged }: ConnectionsSectionProps) {
  const { busy, error, notice, running, run } = useAction(onChanged);
  const [adding, setAdding] = useState<string | null>(null);
  const triggerRef = useReturnFocus(adding);
  const addingConnector = catalog.connectors.find((connector) => connector.provider === adding);
  // A mensagem vai para a linha da conexão que agiu; se a linha já não existe (removida) ou a ação não é de uma linha
  // (conectar), fica na seção.
  const rowOwnsNotice = notice?.target !== undefined && connections.some((entry) => entry.id === notice.target);

  return (
    <PageSection
      title="Conexões"
      description="Credencial de uma conta. O acesso aos dados fica no vínculo do projeto."
    >
      {connections.length === 0 ? (
        <EmptyState>
          Você ainda não conectou nenhuma ferramenta. Escolha uma abaixo: o Spock Studio explica como pegar a
          credencial.
        </EmptyState>
      ) : null}
      <ul className={styles.rows}>
        {connections.map((connection) => (
          <ConnectionRow
            key={connection.id}
            connection={connection}
            connector={catalog.connectors.find((connector) => connector.provider === connection.provider)}
            reach={reach === null ? null : (reach.find((entry) => entry.connectionId === connection.id) ?? null)}
            busy={busy}
            running={runningOn(running, connection.id)}
            notice={notice?.target === connection.id ? notice.text : null}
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
                success: () => `Credencial de ${connection.name} atualizada.`
              })
            }
            onDisconnect={() =>
              void run(() => api.disconnect(connection.id), 'Não foi possível desconectar.', {
                name: 'disconnect',
                target: connection.id,
                success: () => `${connection.name} desconectada: a credencial foi apagada deste computador.`
              })
            }
            onRemove={() =>
              void run(() => api.remove(connection.id), 'Não foi possível remover a conexão.', {
                success: () => `${connection.name} removida: a credencial foi apagada deste computador.`
              })
            }
          />
        ))}
      </ul>

      {notice && !rowOwnsNotice ? <SuccessState>{notice.text}</SuccessState> : null}
      {error ? <ErrorState>{error}</ErrorState> : null}

      {addingConnector ? (
        <ConnectionForm
          key={addingConnector.provider}
          connector={addingConnector}
          busy={busy}
          onCancel={() => setAdding(null)}
          onSubmit={(input) =>
            void run(() => api.connect(input), 'Não foi possível conectar.', {
              success: (connected) => `${connected.name} conectada como ${connected.account}.`
            }).then((ok) => {
              if (ok) setAdding(null);
            })
          }
        />
      ) : (
        <ul className={styles.cards} aria-label="Ferramentas que você pode conectar">
          {catalog.connectors.map((connector) => (
            <li key={connector.provider}>
              <CatalogCard
                title={connector.name}
                description={guideFor(connector.provider)?.summary ?? 'Conecte esta ferramenta.'}
                action={
                  <Button
                    ref={triggerRef(connector.provider)}
                    type="button"
                    variant="outlined"
                    disabled={busy || !catalog.vaultAvailable}
                    onClick={() => setAdding(connector.provider)}
                  >
                    Conectar {connector.name}
                  </Button>
                }
              />
            </li>
          ))}
        </ul>
      )}
    </PageSection>
  );
}
