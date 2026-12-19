import type { Tone } from '@/shared/components';

export const KIND_LABELS: Record<string, string> = {
  pattern: 'Padrão',
  'known-problem': 'Problema conhecido',
  'business-rule': 'Regra de negócio',
  convention: 'Convenção'
};

export const KIND_OPTIONS = Object.entries(KIND_LABELS).map(([value, label]) => ({ value, label }));

export const STATE_LABELS: Record<string, { label: string; tone: Tone }> = {
  candidate: { label: 'Candidato', tone: 'neutral' },
  valid: { label: 'Válido', tone: 'success' },
  superseded: { label: 'Superado', tone: 'neutral' },
  invalidated: { label: 'Invalidado', tone: 'danger' }
};

/** `fresh` não tem aviso: a tela só fala quando o arquivo ancorado mudou ou sumiu. */
export const FRESHNESS_LABELS: Record<string, { label: string; hint: string; tone: Tone }> = {
  stale: {
    label: 'Arquivo mudou',
    hint: 'Um arquivo ancorado mudou depois que você viu este conhecimento. Confira se o texto ainda vale.',
    tone: 'warning'
  },
  anchor_missing: {
    label: 'Arquivo sumiu',
    hint: 'Um arquivo ancorado não existe mais. Confira se o conhecimento ainda faz sentido.',
    tone: 'danger'
  }
};

export const kindLabel = (kind: string) => KIND_LABELS[kind] ?? kind;
