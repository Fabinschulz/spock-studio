import type { Tone } from '@/shared/components';
import type { AssessmentExecution, Publication, PublicationItem } from '@/shared/schema';

import { screenshotsOf } from './evidence';

type Scenario = AssessmentExecution['scenarios'][number];

const STATE_LABELS: Record<string, string> = {
  previewed: 'Prévia, nada foi enviado',
  sending: 'Enviando',
  published: 'Publicada',
  partial: 'Publicada em parte',
  failed: 'Não publicada',
  unknown: 'Desfecho desconhecido'
};

export const publicationStateLabel = (state: string): string => STATE_LABELS[state] ?? state;

export function publicationTone(state: string): Tone {
  if (state === 'published') return 'success';
  if (state === 'partial' || state === 'unknown' || state === 'sending') return 'warning';
  if (state === 'failed') return 'danger';
  return 'neutral';
}

const ITEM_STATE_LABELS: Record<string, string> = {
  pending: 'Vai ser enviado',
  sent: 'Enviado',
  failed: 'Falhou',
  not_sent: 'Não foi enviado',
  duplicate: 'Já publicado antes'
};

export const itemStateLabel = (state: string): string => ITEM_STATE_LABELS[state] ?? state;

export function itemTone(state: string): Tone {
  if (state === 'sent') return 'success';
  if (state === 'failed') return 'danger';
  if (state === 'duplicate') return 'info';
  return 'neutral';
}

const IMAGE_STATE_LABELS: Record<string, string> = {
  pending: 'Vai anexar',
  sent: 'Anexada',
  failed: 'Não anexou',
  not_sent: 'Não foi anexada'
};

export const imageStateLabel = (state: string): string => IMAGE_STATE_LABELS[state] ?? state;

export const itemKindLabel = (item: PublicationItem): string =>
  item.kind === 'comment' ? `Comentário em ${item.destination}` : `Novo item no projeto ${item.destination}`;

/** Defeito é só de quem não passou: um cenário que passou não tem o que reportar. */
export const canBeDefect = (scenario: Scenario): boolean => scenario.state !== 'passed';

/** O que o motor aceita como tipo do item: só texto curto, sem quebra de linha. O motor confere de novo. */
export const DEFAULT_ISSUE_TYPE = 'Bug';

export interface PublicationDraft {
  integrationId: string;
  taskKey: string;
  summary: boolean;
  defects: string[];
  issueType: string;
  images: string[];
}

export const EMPTY_DRAFT: PublicationDraft = {
  integrationId: '',
  taskKey: '',
  summary: true,
  defects: [],
  issueType: DEFAULT_ISSUE_TYPE,
  images: []
};

/** Para onde cada imagem marcada iria: o defeito do cenário dela, se marcado; senão o resumo; senão a escolha está incompleta. */
export function imageTarget(draft: PublicationDraft, scenarioId: string): 'defect' | 'summary' | null {
  if (draft.defects.includes(scenarioId)) return 'defect';
  return draft.summary ? 'summary' : null;
}

/** O que falta para pedir a prévia, em palavras de quem preenche; o motor confere tudo de novo e é ele quem recusa. */
export function draftProblem(draft: PublicationDraft, scenarios: Scenario[]): string | null {
  if (draft.integrationId === '') return 'Escolha o Jira onde publicar.';
  if (!draft.summary && draft.defects.length === 0) return 'Marque o resumo ou ao menos um defeito.';
  if (draft.summary && draft.taskKey.trim() === '')
    return 'Informe a chave da tarefa onde o resumo vira comentário, como APP-12.';
  if (draft.defects.length > 0 && draft.issueType.trim() === '') return 'Informe o tipo do item novo, como Bug.';
  const orphan = scenarios.find((scenario) =>
    screenshotsOf(scenario).some(
      (shot) => draft.images.includes(shot.file) && imageTarget(draft, scenario.scenarioId) === null
    )
  );
  if (orphan)
    return `A imagem do cenário «${orphan.title}» não tem onde ser anexada: marque o defeito dele ou o resumo.`;
  return null;
}

/** A parte da publicação que a pessoa ainda pode agir: só a prévia sem confirmação aceita confirmar. */
export const isPreview = (publication: Publication): boolean => publication.state === 'previewed';

export function formatBytes(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  return `${(bytes / 1024).toFixed(bytes < 10 * 1024 ? 1 : 0)} KB`;
}
