import { CatalogCard, ProviderLogo, StatusLabel } from '@/shared/components';
import type { Connector } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import type { Ref } from 'react';

import { guideFor } from '../domain/connector-guide';

interface AvailableServiceCardProps {
  connector: Connector;
  /** Sem cofre do sistema só se conecta pelo login de uma ferramenta, que não grava nada. */
  vaultAvailable: boolean;
  busy: boolean;
  onConnect: () => void;
  buttonRef?: Ref<HTMLButtonElement>;
}

/** Um serviço que o Spock sabe conectar e que ainda não está conectado. */
export function AvailableServiceCard({
  connector,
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
        <StatusLabel tone={blocked ? 'warning' : 'neutral'}>
          {blocked ? 'Precisa do cofre do sistema' : 'Não conectado'}
        </StatusLabel>
      }
      action={
        <Button ref={buttonRef} type="button" variant="outlined" disabled={busy || blocked} onClick={onConnect}>
          Conectar {connector.name}
        </Button>
      }
    />
  );
}
