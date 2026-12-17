import { errorMessage } from '@/shared/api';
import type { BootRecord, TaskBrief } from '@/shared/schema';
import { useValueStore } from '@/shared/utils';
import { useCallback, useState } from 'react';

import { applyProgress, EMPTY_PROGRESS } from '../domain/boot-progress';
import type { BootApi, BootRequestInput } from '../service/boot-api';
import { createBootSession, type BootSessions, type BootState } from './boot-session';

export type { BootState };

let progressCounter = 0;
/** O canal do andamento de um pedido: único por pedido, para um não ouvir o outro. */
const newProgressId = () => `home-${Date.now().toString(36)}-${(progressCounter += 1)}`;

const REQUEST_FAILED = 'O Spock não conseguiu preparar este pedido.';

interface RunOptions {
  label: string;
  /** O projeto do pedido: o resultado fica na conversa dele. */
  projectId?: string;
  fallback?: string;
  /** O texto que a Home leva adiante se a pessoa continuar na tela sugerida; o registro de um Boot antigo já o traz. */
  text?: string | ((record: BootRecord) => string);
}

/**
 * Uma execução do Boot de cada vez. `request`, `project`, `resume` e `open` devolvem o registro, ou nulo quando o motor não
 * respondeu: quem chama decide o que fazer (a Home volta ao caminho antigo, direto para a tela). Um pedido que chega com
 * outro em andamento é descartado (também nulo): `isRunning` diz quando é esse o caso, porque a resposta do primeiro é a
 * que vale. O resultado de uma retomada e o de um pedido novo caem no mesmo estado, e por isso no mesmo cartão.
 */
export function useBoot(api: BootApi | null, shared?: BootSessions) {
  const [own] = useState(createBootSession);
  // Com sessões de fora (as das conversas dos projetos), o pedido e o resultado sobrevivem à saída da tela.
  const current = shared?.current ?? own;
  const state = useValueStore(current);

  const run = useCallback(
    async (
      { label, projectId, fallback = REQUEST_FAILED, text = '' }: RunOptions,
      call: (api: BootApi, progressId: string) => Promise<{ record: BootRecord; brief?: TaskBrief | null }>
    ) => {
      const session = shared ? shared.of(projectId) : own;
      if (!api || !session.begin()) return null;
      // O andamento é um favor a quem olha: se não der para escutar, o pedido segue e o resultado vem igual no fim.
      const progressId = newProgressId();
      session.set({
        status: 'running',
        label,
        progress: EMPTY_PROGRESS,
        progressId,
        ...(typeof text === 'string' && text ? { text } : {})
      });
      let stopListening = () => {};
      try {
        stopListening = await api.onProgress(progressId, (event) => {
          const now = session.get();
          if (now.status === 'running') session.set({ ...now, progress: applyProgress(now.progress, event) });
        });
      } catch {
        // Sem escuta, sem andamento.
      }
      try {
        const { record, brief = null } = await call(api, progressId);
        session.set({
          status: 'ready',
          record,
          text: typeof text === 'function' ? text(record) : text,
          brief: brief ?? null
        });
        return record;
      } catch (cause) {
        session.set({ status: 'failed', message: errorMessage(cause, fallback) });
        return null;
      } finally {
        stopListening();
        session.end();
      }
    },
    [api, shared, own]
  );

  const request = useCallback(
    (input: BootRequestInput) =>
      run(
        { label: 'Entendendo o pedido…', projectId: input.projectId, text: input.text ?? '' },
        async (boot, progressId) => {
          const response = await boot.start({ ...input, progressId });
          return { record: response.boot, brief: response.brief ?? null };
        }
      ),
    [run]
  );

  const project = useCallback(
    (projectId: string) =>
      run({ label: 'Preparando o projeto…', projectId }, async (boot, progressId) => ({
        record: await boot.project(projectId, progressId)
      })),
    [run]
  );

  const resume = useCallback(
    (projectId: string, bootId: string, sessionId?: string) =>
      run(
        {
          label: 'Retomando o pedido…',
          projectId,
          fallback: 'O Spock não conseguiu retomar este pedido.',
          text: (record) => record.request ?? ''
        },
        async (boot, progressId) => {
          const response = await boot.resume(projectId, bootId, progressId, sessionId);
          return { record: response.boot, brief: response.brief ?? null };
        }
      ),
    [run]
  );

  const open = useCallback(
    (projectId: string, bootId: string) =>
      run(
        {
          label: 'Abrindo o pedido…',
          projectId,
          fallback: 'O Spock não conseguiu abrir este pedido.',
          text: (record) => record.request ?? ''
        },
        async (boot) => {
          const response = await boot.detail(projectId, bootId);
          return { record: response.boot, brief: response.brief ?? null };
        }
      ),
    [run]
  );

  const dismiss = useCallback(() => current.set({ status: 'idle' }), [current]);

  const isRunning = useCallback(() => current.isRunning(), [current]);

  /** Para o pedido em andamento: o motor devolve o Boot interrompido, que pode ser retomado. */
  const cancel = useCallback(async () => {
    const now = current.get();
    if (!api || now.status !== 'running' || !now.progressId) return false;
    try {
      return await api.cancel(now.progressId);
    } catch {
      return false;
    }
  }, [api, current]);

  return { state, request, project, resume, open, dismiss, isRunning, cancel, available: api !== null };
}
