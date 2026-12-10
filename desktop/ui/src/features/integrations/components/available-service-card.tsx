import { CatalogCard, ProviderLogo, StatusLabel } from '@/shared/components';
import type { Connection, Connector } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import type { Ref } from 'react';

import { categoryFor, guideFor } from '../domain/connector-guide';
import styles from './available-service-card.module.scss';

interface AvailableServiceCardProps {
  connector: Connector;
  /** Uma conexão antiga deste serviço que perdeu a credencial: o card diz que é reconectar, não conectar pela primeira vez. */
  previous?: Connection;
  /** Sem cofre do sistema só se conecta pelo login de uma ferramenta, que não grava nada. */
  vaultAvailable: boolean;
  busy: boolean;
  onConnect: () => void;
  buttonRef?: Ref<HTMLButtonElement>;
}

/** Um serviço que o Spock sabe conectar e que ainda não está conectado. */
export function AvailableServiceCard({
  connector,
  previous,
  vaultAvailable,
  busy,
  onConnect,
  buttonRef
}: AvailableServiceCardProps) {
  const blocked = !vaultAvailable && connector.cli === null;
  return (
    <CatalogCard
      icon={<ProviderLogo provider={connector.provider} />}
      title={connector.name}
      description={guideFor(connector.provider)?.summary ?? 'Conecte esta ferramenta.'}
      badge={
        <StatusLabel tone={blocked ? 'warning' : previous ? 'warning' : 'neutral'}>
          {blocked ? 'Precisa do cofre do sistema' : previous ? 'Sem credencial' : 'Não conectado'}
        </StatusLabel>
      }
      action={
        <Button ref={buttonRef} type="button" variant="outlined" disabled={busy || blocked} onClick={onConnect}>
          Conectar {connector.name}
        </Button>
      }
    >
      <p className={styles.meta}>
        <span className={styles.category}>{categoryFor(connector.provider)}</span>
      </p>
      {previous ? (
        <p className={styles.meta}>
          A conexão «{previous.name}» perdeu a credencial: conecte de novo para voltar a ler.
        </p>
      ) : null}
    </CatalogCard>
  );
}
