import type { useBoot } from '@/features/boot';
import type { UseConversation } from '@/features/conversation-state';
import type { AwaitingRequest } from '@/features/conversation-state';
import { useEffect, useRef, useState } from 'react';

type BootHandle = ReturnType<typeof useBoot>;

interface EnvironmentWait {
  projectId: string;
  bootId: string;
  text: string;
  capabilityId: string;
}

interface EnvironmentWaitOptions {
  projectId: string | null;
  boot: BootHandle;
  conversation: UseConversation;
  /** O ambiente foi gravado: o que o motor sabe do projeto mudou. */
  onPrepared: () => void;
  /** Retoma o pedido que parou, como a pessoa o escreveu. */
  resume: (request: Pick<AwaitingRequest, 'text' | 'capabilityId'>) => void;
  announce: (notice: { message: string }) => void;
}

/**
 * O pedido que parou no aviso do ambiente: o Spock prepara com a confirmação da pessoa e o refaz sozinho em seguida. O aviso de
 * preparação fica depois de gravar, para mostrar o resultado; sai quando a pessoa o fecha ou troca de projeto.
 */
export function useEnvironmentWait({
  projectId,
  boot,
  conversation,
  onPrepared,
  resume,
  announce
}: EnvironmentWaitOptions) {
  const [preparedProjectId, setPreparedProjectId] = useState<string | null>(null);
  const [wait, setWait] = useState<EnvironmentWait | null>(null);
  const [signal, setSignal] = useState(0);

  // O fim do preparo chega por um retorno guardado no clique: o que vale é o estado de agora.
  const latest = useRef({ wait, bootState: boot.state });
  useEffect(() => {
    latest.current = { wait, bootState: boot.state };
  });

  const prepareAndContinue = () => {
    if (!projectId || boot.state.status !== 'ready') return;
    const { record, text } = boot.state;
    const capabilityId = record.intent?.capabilityId;
    if (!capabilityId || text.trim() === '') return;
    setWait({ projectId, bootId: record.id, text: text.trim(), capabilityId });
    setSignal((previous) => previous + 1);
  };

  const continueAfterPrepare = () => {
    const { wait: pending, bootState } = latest.current;
    setWait(null);
    if (!pending || pending.projectId !== projectId) return;
    // Quem seguiu para outro pedido enquanto o ambiente era gravado não quer o antigo de volta.
    if (bootState.status !== 'ready' || bootState.record.id !== pending.bootId) return;
    announce({ message: 'Ambiente preparado. Retomando o seu pedido.' });
    resume(pending);
  };

  // Fechar o resultado também desiste da espera: a pessoa não quer mais aquele pedido.
  const dismissResult = () => {
    boot.dismiss();
    conversation.awaiting.set(null);
    setWait(null);
  };

  return {
    signal,
    prepareAndContinue,
    dismissResult,
    /** Há um pedido esperando o ambiente neste projeto: o aviso diz que vai retomá-lo. */
    resumesRequest: (id: string) => wait?.projectId === id,
    isPreparedHere: (id: string) => preparedProjectId === id,
    onPrepared: (id: string) => {
      setPreparedProjectId(id);
      onPrepared();
      continueAfterPrepare();
    },
    onClose: () => {
      setPreparedProjectId(null);
      setWait(null);
    },
    onDeclined: () => setWait(null)
  };
}
