import type { AwaitingRequest } from '@/features/conversation-state';
import { InlineNotice } from '@/shared/components';
import { Button } from '@mariliz/ui-kit';
import { useState } from 'react';

import styles from './awaiting-notice.module.scss';

const PREVIEW_LIMIT = 80;

const WHAT: Record<AwaitingRequest['blocker'], string> = {
  integration: 'o Jira ou o GitHub estiver conectado ao projeto',
  model: 'um modelo de IA estiver configurado'
};

function preview(text: string): string {
  const flat = text.replace(/\s+/g, ' ').trim();
  return flat.length > PREVIEW_LIMIT ? `${flat.slice(0, PREVIEW_LIMIT - 1)}…` : flat;
}

interface AwaitingNoticeProps {
  request: AwaitingRequest;
  /** O Spock retoma sozinho (a espera é desta sessão) ou espera a pessoa pedir. */
  auto: boolean;
  busy: boolean;
  /** Confere agora e, estando pronto, retoma; devolve falso quando a conexão ainda não existe. */
  onTryNow: () => Promise<boolean>;
  onCancel: () => void;
}

/**
 * O que acontece com o pedido que parou por falta de uma conexão: a pessoa vai configurar e, ao voltar, o Spock continua
 * de onde parou, sem ela escrever de novo. Cancelar a espera nunca apaga a conversa.
 */
export function AwaitingNotice({ request, auto, busy, onTryNow, onCancel }: AwaitingNoticeProps) {
  const [stillBlocked, setStillBlocked] = useState(false);
  const quoted = `“${preview(request.text)}”`;

  const tryNow = async () => {
    setStillBlocked(false);
    if (!(await onTryNow())) setStillBlocked(true);
  };

  return (
    <InlineNotice tone="info">
      <p>
        {auto
          ? `O Spock retoma ${quoted} sozinho quando ${WHAT[request.blocker]}.`
          : `${quoted} ficou esperando. Retome quando ${WHAT[request.blocker]}.`}
      </p>
      {stillBlocked ? (
        <p className={styles.still} role="status">
          Ainda não está pronto: confira se a conexão foi salva e vinculada a este projeto.
        </p>
      ) : null}
      <div className={styles.actions}>
        <Button variant="outlined" size="small" disabled={busy} onClick={() => void tryNow()}>
          Já conectei, tentar agora
        </Button>
        <Button variant="text" color="inherit" size="small" onClick={onCancel}>
          Não retomar
        </Button>
      </div>
    </InlineNotice>
  );
}
