import { useAsyncResource } from '@/shared/hooks';
import type { PipelineTaskSummary } from '@/shared/schema/pipeline';
import { useCallback } from 'react';

import type { QualityApi } from '../service/quality-api';

/**
 * As tarefas abertas do projeto que já têm ambiente (branch e worktree), em que as verificações da revisão podem rodar.
 * Sem a lista (motor sem o ciclo, erro de leitura) devolve vazio: a revisão da branch segue como sempre, só sem essa escolha.
 */
export function useTaskEnvironments(api: QualityApi, projectId: string): PipelineTaskSummary[] {
  const tasks = useAsyncResource(useCallback(() => api.tasks(projectId).catch(() => []), [api, projectId]));
  return tasks.status === 'ready' ? tasks.value.filter((task) => task.branch && task.status !== 'done') : [];
}
