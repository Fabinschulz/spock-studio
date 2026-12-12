import type { EngineClient } from '@/shared/api';
import type { LiveFrame } from '@/shared/schema';
import { useEffect, useRef, useState } from 'react';

import { appendFrames } from '../domain/frame-history';
import { readFrame } from '../service/assessment-api';

/** Entre uma leitura e outra: o motor tira um quadro por passo, e um passo de página leva de centenas de milissegundos a alguns segundos. */
export const FRAME_POLL_MS = 1000;

/** Quantos quadros de uma vez uma leitura puxa. O motor guarda poucos; o teto só impede um laço sem fim. */
const DRAIN_LIMIT = 16;

interface Held {
  key: string;
  frames: LiveFrame[];
}

/**
 * Os quadros da página enquanto a execução roda, do mais antigo ao mais novo. Lê uma vez ao abrir (tudo o que o motor guardou) e, enquanto
 * `active`, a cada segundo, puxando em sequência tudo o que veio depois do último: dois passos que terminam entre duas leituras não
 * perdem um quadro. Quando a execução termina, lê uma última vez, para ficar o quadro final. Um quadro que não veio é só um quadro a
 * menos: a execução não depende dele. Os quadros de uma execução anterior não aparecem na seguinte: `runId` troca a chave.
 */
export function useLiveFrames(
  client: EngineClient,
  projectId: string,
  assessmentId: string,
  runId: string | null,
  active: boolean
): LiveFrame[] {
  const key = `${assessmentId}:${runId ?? ''}`;
  const [held, setHeld] = useState<Held>({ key, frames: [] });
  const lastSeq = useRef<{ key: string; seq: number } | null>(null);

  useEffect(() => {
    let stopped = false;
    const read = async () => {
      const arrived: LiveFrame[] = [];
      try {
        for (let count = 0; count < DRAIN_LIMIT; count += 1) {
          // A primeira leitura parte do zero: traz tudo o que o motor guardou, na ordem, e a tela reaberta no meio da execução vê o que já passou.
          const after = lastSeq.current?.key === key ? lastSeq.current.seq : 0;
          const next = await readFrame(client, projectId, assessmentId, after);
          if (stopped || !next) break;
          lastSeq.current = { key, seq: next.seq };
          arrived.push(next);
        }
      } catch {
        // Um quadro a menos: a próxima leitura tenta de novo.
      }
      if (!stopped && arrived.length > 0) {
        setHeld((current) => ({
          key,
          frames: appendFrames(current.key === key ? current.frames : [], arrived)
        }));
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

  return held.key === key ? held.frames : [];
}
