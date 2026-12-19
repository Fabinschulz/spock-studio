import { errorMessage } from '@/shared/api';
import { useAsyncResource } from '@/shared/hooks';
import type { GitIgnorePlan, GitIgnoreResult } from '@/shared/schema';
import { useCallback, useState } from 'react';

import type { GitIgnoreApi } from '../service/gitignore-api';

export type GitIgnoreAction =
  | { status: 'idle' }
  | { status: 'reviewing' }
  | { status: 'applying' }
  | { status: 'applied'; result: GitIgnoreResult }
  | { status: 'reverting'; result: GitIgnoreResult }
  | { status: 'reverted' }
  | { status: 'failed'; message: string };

const failed = (cause: unknown, fallback: string): GitIgnoreAction => ({
  status: 'failed',
  message: errorMessage(cause, fallback)
});

/** Lê o plano ao montar; revisar, aprovar e, se preciso, desfazer. O plano é relido depois de cada gravação. */
export function useGitIgnore(api: GitIgnoreApi, projectId: string) {
  const plan = useAsyncResource<GitIgnorePlan>(
    useCallback(() => api.plan(projectId), [api, projectId]),
    { keepPrevious: true }
  );
  const reload = plan.reload;
  const [action, setAction] = useState<GitIgnoreAction>({ status: 'idle' });

  const review = useCallback(() => setAction({ status: 'reviewing' }), []);
  const close = useCallback(() => setAction({ status: 'idle' }), []);

  const apply = useCallback(
    async (planId: string) => {
      setAction({ status: 'applying' });
      try {
        const result = await api.apply(projectId, planId);
        setAction(
          result.outcome === 'completed'
            ? { status: 'applied', result }
            : { status: 'failed', message: result.error ?? 'O .gitignore não foi gravado.' }
        );
      } catch (cause) {
        setAction(failed(cause, 'Não foi possível gravar o .gitignore.'));
      } finally {
        reload();
      }
    },
    [api, projectId, reload]
  );

  const revert = useCallback(
    async (result: GitIgnoreResult) => {
      setAction({ status: 'reverting', result });
      try {
        await api.revert(projectId, result.runId);
        setAction({ status: 'reverted' });
      } catch (cause) {
        setAction(failed(cause, 'Não foi possível desfazer a gravação.'));
      } finally {
        reload();
      }
    },
    [api, projectId, reload]
  );

  return { plan, action, review, close, apply, revert };
}
