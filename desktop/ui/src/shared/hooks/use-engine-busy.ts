import { engineRequestsPending, subscribeEngineActivity } from '@/shared/api';
import { useEffect, useState, useSyncExternalStore } from 'react';

// Pergunta rápida não pisca a tela: o aviso só aparece se a espera passa de meio segundo, e fica um instante depois de
// acabar. As leituras de fundo (a lista de atividade, o registro) respondem antes disso e nunca o acendem.
const SHOW_AFTER_MS = 500;
const HIDE_AFTER_MS = 400;

/** Verdadeiro enquanto o motor está trabalhando em algo que demora. */
export function useEngineBusy(): boolean {
  const pending = useSyncExternalStore(subscribeEngineActivity, engineRequestsPending, () => 0);
  const [visible, setVisible] = useState(false);

  useEffect(() => {
    if (pending > 0) {
      const timer = window.setTimeout(() => setVisible(true), SHOW_AFTER_MS);
      return () => window.clearTimeout(timer);
    }
    if (!visible) return;
    const timer = window.setTimeout(() => setVisible(false), HIDE_AFTER_MS);
    return () => window.clearTimeout(timer);
  }, [pending, visible]);

  return visible;
}
