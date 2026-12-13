import type { EngineClient } from '@/shared/api';
import { useAsyncResource } from '@/shared/hooks';
import { useCallback } from 'react';

import {
  listAssessments,
  listPublications,
  listPublicationTargets,
  readAssessment,
  readExecution,
  readHistory,
  readPlan,
  readProposal,
  readReport
} from '../service/assessment-api';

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

/** O plano que o motor guardou para a avaliação; o que a aprovação vale é a impressão dele. */
export function useStoredPlan(client: EngineClient, projectId: string, assessmentId: string) {
  return useAsyncResource(
    useCallback(() => readPlan(client, projectId, assessmentId), [client, projectId, assessmentId]),
    { keepPrevious: true }
  );
}

/** O plano que o agente gravou no projeto, conferido pelo motor. Ler de novo traz o que ele gravou depois. */
export function useProposal(client: EngineClient, projectId: string) {
  return useAsyncResource(
    useCallback(() => readProposal(client, projectId), [client, projectId]),
    { keepPrevious: true }
  );
}

export function useExecution(client: EngineClient, projectId: string, assessmentId: string) {
  return useAsyncResource(
    useCallback(() => readExecution(client, projectId, assessmentId), [client, projectId, assessmentId]),
    { keepPrevious: true }
  );
}

export function useReport(client: EngineClient, projectId: string, assessmentId: string) {
  return useAsyncResource(
    useCallback(() => readReport(client, projectId, assessmentId), [client, projectId, assessmentId]),
    { keepPrevious: true }
  );
}

/** O histórico do projeto e as contagens. Ler de novo mantém o que estava na tela. */
export function useHistory(client: EngineClient, projectId: string) {
  return useAsyncResource(
    useCallback(() => readHistory(client, projectId), [client, projectId]),
    { keepPrevious: true }
  );
}

export function usePublicationTargets(client: EngineClient, projectId: string) {
  return useAsyncResource(
    useCallback(() => listPublicationTargets(client, projectId), [client, projectId]),
    { keepPrevious: true }
  );
}

/** O histórico de publicações desta avaliação. Ler de novo mantém o que estava na tela. */
export function usePublications(client: EngineClient, projectId: string, assessmentId: string) {
  return useAsyncResource(
    useCallback(() => listPublications(client, projectId, assessmentId), [client, projectId, assessmentId]),
    { keepPrevious: true }
  );
}
