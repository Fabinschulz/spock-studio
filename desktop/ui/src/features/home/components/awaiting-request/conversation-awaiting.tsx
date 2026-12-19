import type { BootApi } from '@/features/boot';
import { resumesByItself, type AwaitingRequest } from '@/features/conversation-state';

import { AwaitingNotice } from './awaiting-notice';
import { useAwaitingResume } from '../../hooks/use-awaiting-resume';

interface ConversationAwaitingProps {
  api: BootApi | null;
  projectId: string | null;
  /** O pedido que parou por falta de conexão; sem ele, não há o que conferir nem mostrar. */
  awaiting: AwaitingRequest | null;
  /** Há um pedido em andamento: a conferência espera. */
  busy: boolean;
  onResume: (request: AwaitingRequest) => void;
  onCancel: () => void;
}

/** O pedido que espera uma conexão: o aviso junto do campo e a conferência de que ela já existe. */
export function ConversationAwaiting({
  api,
  projectId,
  awaiting,
  busy,
  onResume,
  onCancel
}: ConversationAwaitingProps) {
  const auto = awaiting ? resumesByItself(awaiting) : false;
  const { checkNow } = useAwaitingResume({ api, projectId, awaiting, busy, auto, onReady: onResume });
  if (!awaiting) return null;
  return <AwaitingNotice request={awaiting} auto={auto} busy={busy} onTryNow={checkNow} onCancel={onCancel} />;
}
