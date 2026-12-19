import type { EngineClient } from '@/shared/api';
import { InlineNotice } from '@/shared/components';
import { paths } from '@/shared/routing';
import { Button } from '@mariliz/ui-kit';

import styles from '../../home-page.module.scss';
import { PrepareEnvironmentNotice } from '../prepare-environment/prepare-environment-notice';
import type { useEnvironmentWait } from '../../hooks/use-environment-wait';

interface ComposerNoticesProps {
  client: EngineClient;
  /** O projeto aberto; sem ele, o campo não tem o que avisar sobre ambiente. */
  projectId: string | null;
  engineReady: boolean;
  /** Sem modelo nem agente, e a conversa ainda não começou: o Spock só responde pelas leituras do projeto. */
  noModel: boolean;
  /** O motor diz que o ambiente do projeto ainda não foi preparado. */
  environmentUnprepared: boolean;
  environmentWait: ReturnType<typeof useEnvironmentWait>;
}

/**
 * Os avisos ficam junto do campo, onde a pessoa está olhando, e só quando mudam o que acontece com o pedido. O aviso de "sem
 * modelo" abre a conversa; depois dela o campo só mantém o chip, e cada resposta já diz o que fez sem o modelo.
 */
export function ComposerNotices({
  client,
  projectId,
  engineReady,
  noModel,
  environmentUnprepared,
  environmentWait
}: ComposerNoticesProps) {
  if (!engineReady || !projectId) return null;
  const showPrepare = environmentUnprepared || environmentWait.isPreparedHere(projectId);
  if (!noModel && !showPrepare) return null;

  return (
    <div className={styles.notices}>
      {noModel ? (
        <InlineNotice tone="warning">
          Nenhum modelo conectado: o Spock responde pelas leituras do projeto, sem conversar.{' '}
          <Button variant="text" size="small" href={paths.connectionsModels}>
            Configurar o modelo
          </Button>
        </InlineNotice>
      ) : null}
      {showPrepare ? (
        <PrepareEnvironmentNotice
          key={projectId}
          client={client}
          projectId={projectId}
          onPrepared={() => environmentWait.onPrepared(projectId)}
          onClose={environmentWait.onClose}
          onDeclined={environmentWait.onDeclined}
          startSignal={environmentWait.signal}
          resumesRequest={environmentWait.resumesRequest(projectId)}
        />
      ) : null}
    </div>
  );
}
