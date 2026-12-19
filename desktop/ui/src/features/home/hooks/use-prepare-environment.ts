import { createHarnessApi, initialEnvironments, waitForRun } from '@/features/configure-project';
import { errorMessage, type EngineClient } from '@/shared/api';
import type { ConfigurationPlan, RunResult } from '@/shared/schema';
import { useCallback, useEffect, useMemo, useRef, useState } from 'react';

import { fileCount, summarizePlan, type PrepareSummary } from '../domain/prepare-summary';

export type PrepareState =
  | { status: 'idle' }
  | { status: 'planning' }
  | { status: 'review'; plan: ConfigurationPlan; summary: PrepareSummary; environments: string[] }
  | { status: 'applying' }
  | { status: 'done'; result: RunResult }
  | { status: 'error'; message: string };

const READ_FAILED = 'O Spock não conseguiu ler o projeto para preparar o ambiente.';
const APPLY_FAILED = 'A preparação não terminou. Nada novo foi confirmado; confira o resultado em Configurar.';

/**
 * Descobre, planeja e aplica o ambiente (Harness) do projeto sem a jornada de cinco passos: ler e planejar não gravam
 * nada, e a gravação só acontece em `confirm`, depois de a pessoa ver quais arquivos entram. O que o plano traz além de
 * criar e atualizar (remover, conflito, comandos) fica para Configurar.
 */
export function usePrepareEnvironment(client: EngineClient, projectId: string, onPrepared: () => void) {
  const api = useMemo(() => createHarnessApi(client), [client]);
  const [state, setState] = useState<PrepareState>({ status: 'idle' });
  const alive = useRef(true);
  const busy = useRef(false);

  useEffect(() => {
    alive.current = true;
    return () => {
      alive.current = false;
    };
  }, []);

  const set = useCallback((next: PrepareState) => {
    if (alive.current) setState(next);
  }, []);

  const start = useCallback(async () => {
    if (busy.current) return;
    busy.current = true;
    set({ status: 'planning' });
    try {
      const environments = initialEnvironments(await api.discover(projectId));
      const plan = await api.plan({ projectId, ...(environments.length ? { aiEnvironments: environments } : {}) });
      set({ status: 'review', plan, summary: summarizePlan(plan), environments });
    } catch (error) {
      set({ status: 'error', message: errorMessage(error, READ_FAILED) });
    } finally {
      busy.current = false;
    }
  }, [api, projectId, set]);

  const confirm = useCallback(async () => {
    if (busy.current || state.status !== 'review' || fileCount(state.summary) === 0) return;
    busy.current = true;
    const { plan, summary } = state;
    set({ status: 'applying' });
    try {
      const result = await waitForRun(
        api,
        async () => (await api.apply({ projectId, planId: plan.planId, ...summary.input })).runId,
        {}
      );
      set({ status: 'done', result });
      if (result.changesApplied && !result.rolledBack) onPrepared();
    } catch (error) {
      set({ status: 'error', message: errorMessage(error, APPLY_FAILED) });
    } finally {
      busy.current = false;
    }
  }, [api, projectId, state, set, onPrepared]);

  const cancel = useCallback(() => {
    if (!busy.current) set({ status: 'idle' });
  }, [set]);

  return { state, start, confirm, cancel };
}
