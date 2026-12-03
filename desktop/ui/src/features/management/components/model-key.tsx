import { EmptyState, InlineNotice } from '@/shared/components';
import { pathTo } from '@/shared/routing';
import type { ReactNode } from 'react';
import { Link } from 'react-router';

import type { AskError } from '../hooks/use-ask';

function KeySettingsLink() {
  return <Link to={pathTo('connectionsModels')}>Configurar em Modelos de IA</Link>;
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
          Configure a chave em <Link to={pathTo('connectionsModels')}>Conexões › Modelos de IA</Link>.
        </>
      ) : null}
    </InlineNotice>
  );
}
