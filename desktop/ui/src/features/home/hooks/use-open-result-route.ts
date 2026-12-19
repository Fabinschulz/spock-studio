import type { BootState } from '@/features/boot';
import { awaitingFromRecord } from '@/features/conversation-state';
import type { useWorkspaceSession } from '@/features/workspace-session';
import { handoffState, returnState } from '@/shared/routing';
import { useNavigate } from 'react-router';

type SessionHandle = ReturnType<typeof useWorkspaceSession>;

/** Sai do resultado para a tela que ele indicou, deixando o rastro na conversa e o texto do pedido para a tela seguinte. */
export function useOpenResultRoute(session: SessionHandle) {
  const navigate = useNavigate();
  return (result: Extract<BootState, { status: 'ready' }>, route: string) => {
    const label = result.record.result?.routeLabel ?? 'Abrir';
    const bootId = result.record.id;
    void session.appendCrumbs([{ route, label, bootId }]);
    // Quem sai para ligar a conexão que faltava ganha o caminho de volta para a conversa.
    const waiting = awaitingFromRecord(result.record, result.text) !== null;
    navigate(route, {
      state: {
        ...handoffState(result.text, undefined, bootId),
        ...(waiting ? returnState({ to: 'home', label: 'a conversa' }) : {})
      }
    });
  };
}
