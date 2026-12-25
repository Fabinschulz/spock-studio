import { listAssessments, readData } from '@/features/quality-assessment';
import type { EngineClient } from '@/shared/api';
import { useAsyncResource } from '@/shared/hooks';
import { useCallback, useEffect, useRef } from 'react';

import type { SideData } from '../domain/parity-observation';
import { readParityObservation, readParityScenarios } from '../service/project-api';

export const OBSERVATION_POLL_MS = 3000;

/** Os cenários do par como a pessoa os lê antes de aprovar. O agente pode regravar o arquivo: a tela relê a pedido. */
export function useParityScenarios(client: EngineClient, pairId: string) {
  return useAsyncResource(
    useCallback(() => readParityScenarios(client, pairId), [client, pairId]),
    { keepPrevious: true }
  );
}

/**
 * A observação que vale para o par. Enquanto algum lado executa a leitura se refaz sozinha; quando as duas execuções
 * terminam, `onFinished` avisa quem depende do resultado (os estados de paridade leem os fatos daqui).
 */
export function useParityObservation(client: EngineClient, pairId: string, onFinished: () => void) {
  const resource = useAsyncResource(
    useCallback(() => readParityObservation(client, pairId), [client, pairId]),
    { keepPrevious: true }
  );
  const state = resource.status === 'ready' ? (resource.value.observation?.state ?? null) : null;
  const { reload } = resource;
  const wasRunning = useRef(false);

  useEffect(() => {
    if (state !== 'running') return;
    const timer = setInterval(reload, OBSERVATION_POLL_MS);
    return () => clearInterval(timer);
  }, [state, reload]);

  useEffect(() => {
    // Uma leitura que falhou no meio não é o fim da execução: só o resultado terminado avisa.
    if (state === 'finished' && wasRunning.current) onFinished();
    if (state !== null) wasRunning.current = state === 'running';
  }, [state, onFinished]);

  return resource;
}

/** As avaliações do sistema do projeto de um lado do par. */
export function useSideAssessments(client: EngineClient, projectId: string) {
  return useAsyncResource(
    useCallback(() => listAssessments(client, projectId), [client, projectId]),
    { keepPrevious: true }
  );
}

/** Os dados de teste da avaliação escolhida num lado. Sem avaliação escolhida nada é pedido ao motor. */
export function useSideData(client: EngineClient, projectId: string, assessmentId: string | null): SideData {
  const resource = useAsyncResource(
    useCallback(
      () => (assessmentId ? readData(client, projectId, assessmentId) : Promise.resolve(null)),
      [client, projectId, assessmentId]
    )
  );
  if (!assessmentId) return { view: null, state: 'idle' };
  if (resource.status === 'ready') return { view: resource.value, state: 'ready' };
  return { view: null, state: resource.status === 'error' ? 'failed' : 'loading' };
}
