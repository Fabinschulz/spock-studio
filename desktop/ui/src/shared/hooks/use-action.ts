import { errorMessage } from '@/shared/api';
import { useCallback, useState } from 'react';

/**
 * A mensagem de sucesso sai do resultado da ação, não de ela não ter falhado: `connection.test`, por exemplo, não falha
 * quando o provedor recusa a credencial, só marca a conexão com erro. `target` diz a que linha a mensagem pertence.
 */
export interface ActionNotice {
  text: string;
  target?: string;
}

/** Qual ação está rodando, e em que linha: o botão dela diz o que faz, e os outros só ficam desabilitados. */
export interface RunningAction {
  name: string;
  target?: string;
}

interface RunOptions<T> {
  success?: (result: T) => string | null;
  target?: string;
  /** O nome da ação, para o botão que a disparou trocar o rótulo enquanto ela roda. */
  name?: string;
}

/** O nome da ação em andamento naquela linha; `null` quando a que roda é de outra linha, ou não há nenhuma. */
export function runningOn(running: RunningAction | null, target: string): string | null {
  return running?.target === target ? running.name : null;
}

export function useAction(onDone: () => void) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<ActionNotice | null>(null);
  const [running, setRunning] = useState<RunningAction | null>(null);

  const run = useCallback(
    async <T>(
      action: () => Promise<T>,
      failure: string,
      { success, target, name }: RunOptions<T> = {}
    ): Promise<boolean> => {
      setBusy(true);
      setRunning(name === undefined ? null : { name, target });
      setError(null);
      setNotice(null);
      try {
        const result = await action();
        onDone();
        const text = success?.(result) ?? null;
        setNotice(text === null ? null : { text, target });
        return true;
      } catch (cause) {
        setError(errorMessage(cause, failure));
        return false;
      } finally {
        setBusy(false);
        setRunning(null);
      }
    },
    [onDone]
  );

  /** Um resultado que não veio de uma ação desta tela (um aviso do motor): mostra a mensagem e limpa o erro anterior. */
  const announce = useCallback((text: string, target?: string) => {
    setError(null);
    setNotice({ text, target });
  }, []);

  return { busy, error, notice, running, run, announce };
}
