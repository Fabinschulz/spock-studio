import type { EngineClient } from '@/shared/api';
import type { LiveFrame } from '@/shared/schema';
import { useEffect, useRef, useState } from 'react';

import { readFrame } from '../service/assessment-api';

/** Entre um quadro e outro: o motor tira um por passo, e um passo de página leva de centenas de milissegundos a alguns segundos. */
export const FRAME_POLL_MS = 1000;

interface Held {
  key: string;
  frame: LiveFrame | null;
}

/**
 * O quadro mais novo da página enquanto a execução roda. Lê uma vez ao abrir, e a cada segundo enquanto `active`; quando a execução
 * termina, lê uma última vez, para ficar o quadro final. Um quadro que não veio é só um quadro a menos: a execução não depende dele.
 * O quadro de uma execução anterior não aparece na seguinte: `runId` troca a chave.
 */
export function useLiveFrame(
  client: EngineClient,
  projectId: string,
  assessmentId: string,
  runId: string | null,
  active: boolean
): LiveFrame | null {
  const key = `${assessmentId}:${runId ?? ''}`;
  const [held, setHeld] = useState<Held>({ key, frame: null });
  const lastSeq = useRef<{ key: string; seq: number } | null>(null);

  useEffect(() => {
    let stopped = false;
    const read = async () => {
      const after = lastSeq.current?.key === key ? lastSeq.current.seq : null;
      try {
        const next = await readFrame(client, projectId, assessmentId, after);
        if (stopped || !next) return;
        lastSeq.current = { key, seq: next.seq };
        setHeld({ key, frame: next });
      } catch {
        // Um quadro a menos: a próxima leitura tenta de novo.
      }
    };
    void read();
    if (!active) return () => void (stopped = true);
    const timer = setInterval(() => void read(), FRAME_POLL_MS);
    return () => {
      stopped = true;
      clearInterval(timer);
    };
  }, [client, projectId, assessmentId, key, active]);

  return held.key === key ? held.frame : null;
}
