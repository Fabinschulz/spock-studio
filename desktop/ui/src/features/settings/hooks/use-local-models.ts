import { useAsyncResource } from '@/shared/hooks';
import type { LocalModelsStatus } from '@/shared/schema';
import { useCallback, useEffect, useState } from 'react';

import { isDownloading } from '../domain/local-model-labels';
import { describeFailure } from '../domain/model-errors';
import type { LocalModelApi } from '../service/local-model-api';
import type { Feedback, FeedbackTarget } from './use-model-settings';

export const LOCAL_POLL_MS = 1000;

/** O retorno de ações que não são de um modelo (verificar o motor) aparece no aviso do motor. */
export const ENGINE_TARGET = 'local:engine';

/**
 * O download roda no motor, fora de qualquer pedido da tela: enquanto houver um, o estado é lido de novo a cada segundo
 * (uma leitura de cada vez) e o andamento aparece no cartão. Sem download, nada é consultado.
 */
export function useLocalModels(api: LocalModelApi) {
  const load = useCallback(() => api.status(), [api]);
  const initial = useAsyncResource(load);
  // O que as ações e a leitura periódica devolveram vale mais que a leitura inicial.
  const [updated, setUpdated] = useState<LocalModelsStatus | null>(null);
  const [busy, setBusy] = useState(false);
  const [feedback, setFeedback] = useState<Feedback | null>(null);

  const status = updated ?? (initial.status === 'ready' ? initial.value : null);
  const loadError =
    status === null && initial.status === 'error'
      ? describeFailure(initial.error, 'Não foi possível ler os modelos locais.')
      : null;
  const downloading = isDownloading(status);

  useEffect(() => {
    if (!downloading) return;
    let active = true;
    let timer: ReturnType<typeof setTimeout> | undefined;
    const tick = async () => {
      try {
        const next = await api.status();
        if (active) setUpdated(next);
      } catch {
        // O andamento é um extra: a próxima leitura tenta de novo.
      }
      if (active) timer = setTimeout(() => void tick(), LOCAL_POLL_MS);
    };
    timer = setTimeout(() => void tick(), LOCAL_POLL_MS);
    return () => {
      active = false;
      clearTimeout(timer);
    };
  }, [api, downloading]);

  const run = useCallback(
    async (
      target: FeedbackTarget,
      action: () => Promise<LocalModelsStatus>,
      failure: string,
      success: string | null
    ): Promise<boolean> => {
      setBusy(true);
      setFeedback(null);
      try {
        setUpdated(await action());
        if (success) setFeedback({ target, tone: 'success', text: success });
        return true;
      } catch (cause) {
        setFeedback({ target, tone: 'danger', text: describeFailure(cause, failure) });
        return false;
      } finally {
        setBusy(false);
      }
    },
    []
  );

  const pull = useCallback(
    (model: string) => run(`local:${model}`, () => api.pull(model), 'Não foi possível começar o download.', null),
    [api, run]
  );

  const cancel = useCallback(
    (model: string) =>
      run(`local:${model}`, () => api.cancel(model), 'Não foi possível cancelar o download.', 'Download cancelado.'),
    [api, run]
  );

  const remove = useCallback(
    (model: string, name: string) =>
      run(
        `local:${model}`,
        () => api.remove(model),
        'Não foi possível remover o modelo.',
        `${name} removido deste computador.`
      ),
    [api, run]
  );

  const activate = useCallback(
    (model: string, name: string) =>
      run(
        `local:${model}`,
        () => api.activate(model),
        'Não foi possível usar este modelo.',
        `${name} é o modelo local em uso.`
      ),
    [api, run]
  );

  const deactivate = useCallback(
    (model: string) =>
      run(
        `local:${model}`,
        () => api.activate(null),
        'Não foi possível parar de usar o modelo local.',
        'O Spock deixou de usar o modelo local.'
      ),
    [api, run]
  );

  // Depois de instalar ou abrir o Ollama a pessoa volta aqui: ler de novo troca o aviso pela lista, sem reabrir a tela.
  const recheck = useCallback(
    () => run(ENGINE_TARGET, () => api.status(), 'Não foi possível verificar o motor.', null),
    [api, run]
  );

  const setAiProfile = useCallback(
    (profile: string) =>
      run(
        ENGINE_TARGET,
        () => api.setAiProfile(profile),
        'Não foi possível gravar o perfil do motor local.',
        'Perfil do motor local atualizado.'
      ),
    [api, run]
  );

  return {
    status,
    busy,
    loadError,
    reload: initial.reload,
    feedback,
    pull,
    cancel,
    remove,
    activate,
    deactivate,
    recheck,
    setAiProfile
  };
}
