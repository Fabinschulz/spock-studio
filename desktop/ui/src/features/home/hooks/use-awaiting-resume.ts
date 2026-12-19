import type { AwaitingRequest } from '@/features/conversation-state';
import type { BootApi } from '@/features/boot';
import { useCallback, useEffect, useRef } from 'react';

interface Options {
  api: BootApi | null;
  projectId: string | null;
  awaiting: AwaitingRequest | null;
  /** Há um pedido em andamento: a conferência espera, para não disputar a vez com ele. */
  busy: boolean;
  /** Retomar sozinho vale só para a espera de agora: uma de outra sessão do aplicativo espera a pessoa pedir. */
  auto: boolean;
  onReady: (request: AwaitingRequest) => void;
}

/**
 * Confere com o motor se a conexão que faltava já existe. Quem diz é a disponibilidade da atividade no projeto, a mesma que
 * o motor usa para barrar o pedido: a tela não adivinha. Confere ao abrir a Home, ao voltar o foco para a janela (a pessoa
 * pode ter ligado o serviço no navegador) e quando a pessoa pede.
 */
export function useAwaitingResume({ api, projectId, awaiting, busy, auto, onReady }: Options) {
  const checking = useRef(false);
  const ready = useRef(onReady);
  useEffect(() => {
    ready.current = onReady;
  }, [onReady]);

  const bootId = awaiting?.bootId ?? null;
  const capabilityId = awaiting?.capabilityId ?? null;

  const check = useCallback(async (): Promise<boolean> => {
    if (!api || !projectId || !awaiting || checking.current) return false;
    checking.current = true;
    try {
      const { capabilities } = await api.capabilities(projectId);
      const availability = capabilities.find((capability) => capability.id === awaiting.capabilityId)?.availability;
      if (availability !== 'available' && availability !== 'partial') return false;
      ready.current(awaiting);
      return true;
    } catch {
      return false;
    } finally {
      checking.current = false;
    }
    // A conferência vale para este pedido: trocar de pedido a refaz, e mudar outra coisa da tela não.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [api, projectId, bootId, capabilityId]);

  useEffect(() => {
    if (!auto || busy) return;
    void check();
  }, [auto, busy, check]);

  useEffect(() => {
    if (!auto) return;
    const onFocus = () => void check();
    window.addEventListener('focus', onFocus);
    return () => window.removeEventListener('focus', onFocus);
  }, [auto, check]);

  return { checkNow: check };
}
