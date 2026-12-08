import type { EngineClient } from '@/shared/api';
import { useAsyncResource } from '@/shared/hooks';
import { useCallback } from 'react';

import { listAssessments, readAssessment } from '../service/assessment-api';

/** As avaliações do projeto, da mais recente para a mais antiga. "Ler de novo" mantém a lista anterior na tela. */
export function useAssessments(client: EngineClient, projectId: string) {
  return useAsyncResource(
    useCallback(() => listAssessments(client, projectId), [client, projectId]),
    { keepPrevious: true }
  );
}

export function useAssessment(client: EngineClient, projectId: string, assessmentId: string) {
  return useAsyncResource(
    useCallback(() => readAssessment(client, projectId, assessmentId), [client, projectId, assessmentId]),
    { keepPrevious: true }
  );
}
