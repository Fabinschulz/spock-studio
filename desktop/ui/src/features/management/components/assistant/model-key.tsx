import { EmptyState, InlineNotice } from '@/shared/components';
import { pathTo } from '@/shared/routing';
import { Button } from '@mariliz/ui-kit';
import type { ReactNode } from 'react';

import type { AskError } from '../../hooks/use-ask';

function KeySettingsLink() {
  return (
    <Button type="button" variant="outlined" size="small" href={pathTo('connectionsModels')}>
      Configurar em Modelos de IA
    </Button>
  );
}

/** `children` diz o que o modelo faria nesta tela; o caminho para a chave é sempre o mesmo. */
export function ModelKeyNotice({ children }: { children: ReactNode }) {
  return (
    <EmptyState title="Nenhuma chave de modelo configurada" action={<KeySettingsLink />}>
      {children}
    </EmptyState>
  );
}

/** Erro de uma ação (perguntar): aviso em linha, não o estado de erro de carregamento, que oferece "Tentar de novo". */
export function AskErrorNotice({ error }: { error: AskError }) {
  return (
    <InlineNotice tone="danger">
      {error.message}
      {error.needsKey ? (
        <>
          {' '}
          Configure a chave em{' '}
          <Button type="button" variant="text" size="small" href={pathTo('connectionsModels')}>
            Conexões › Modelos de IA
          </Button>
          .
        </>
      ) : null}
    </InlineNotice>
  );
}
