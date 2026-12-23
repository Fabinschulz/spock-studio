import type { DestinationOptions, DestinationVersion } from '@/shared/schema';

import type { DestinationRecordRequest } from '../service/project-api';

export const NO_DATA = 'Sem dado';

/** Valor das opções "fora do catálogo" nos seletores de tecnologia e de linha. */
export const OTHER = '__other__';

export type DestinationTone = 'success' | 'warning' | 'danger' | 'neutral';

/** A data de um dia (`AAAA-MM-DD` ou instante ISO) como se lê aqui, sem depender do fuso de quem abre a tela. */
export function dayLabel(iso: string | null): string {
  const match = /^(\d{4})-(\d{2})-(\d{2})/.exec(iso ?? '');
  return match ? `${match[3]}/${match[2]}/${match[1]}` : NO_DATA;
}

export function channelLabel(channel: string | null): string {
  switch (channel) {
    case 'lts':
      return 'LTS';
    case 'sts':
      return 'STS';
    case 'current':
      return 'Linha atual';
    case 'stable':
      return 'Linha estável';
    case 'preview':
      return 'Pré-lançamento';
    case null:
    case '':
      return NO_DATA;
    default:
      return channel;
  }
}

/** A situação do suporte como o catálogo dizia; o que o catálogo não sabe é "Sem dado", nunca um palpite. */
export function supportStatus(status: string | null): { label: string; tone: DestinationTone } {
  switch (status) {
    case 'active':
      return { label: 'Suporte ativo', tone: 'success' };
    case 'maintenance':
      return { label: 'Em manutenção', tone: 'warning' };
    case 'eol':
      return { label: 'Sem suporte', tone: 'danger' };
    case 'preview':
      return { label: 'Ainda não lançada', tone: 'warning' };
    case 'vendor':
      return { label: 'Depende do fornecedor', tone: 'neutral' };
    default:
      return { label: NO_DATA, tone: 'neutral' };
  }
}

export function versionSupport(version: DestinationVersion): { label: string; tone: DestinationTone } {
  if (version.catalog === 'technology-unknown') {
    return { label: `${NO_DATA} (tecnologia fora do catálogo)`, tone: 'neutral' };
  }
  if (version.catalog === 'line-unknown') return { label: `${NO_DATA} (linha fora do catálogo)`, tone: 'neutral' };
  return supportStatus(version.status);
}

/** A linha que a política recomendava no dia, dita em relação à candidata: a mais recente não é presumida. */
export function policyNote(version: DestinationVersion): string {
  if (version.recommended === null) return NO_DATA;
  return version.recommended === version.cycle
    ? `${version.recommended} (é a candidata)`
    : `${version.recommended} (a candidata é outra)`;
}

export interface DestinationVersionDraft {
  /** O id do catálogo, `OTHER` ou vazio (nada escolhido). */
  technology: string;
  otherTechnology: string;
  /** A linha do catálogo, `OTHER` ou vazio. */
  line: string;
  otherLine: string;
}

export interface DestinationDraft {
  versions: DestinationVersionDraft[];
  rationale: string;
  database: string;
  hosting: string;
  pipeline: string;
  discarded: { option: string; reason: string }[];
  /** Vazio quando o projeto de destino ainda não existe. */
  projectId: string;
}

export const emptyVersionDraft = (): DestinationVersionDraft => ({
  technology: '',
  otherTechnology: '',
  line: '',
  otherLine: ''
});

export const emptyDestinationDraft = (): DestinationDraft => ({
  versions: [emptyVersionDraft()],
  rationale: '',
  database: '',
  hosting: '',
  pipeline: '',
  discarded: [],
  projectId: ''
});

const technologyOf = (draft: DestinationVersionDraft): string =>
  (draft.technology === OTHER ? draft.otherTechnology : draft.technology).trim();

/** Tecnologia fora do catálogo não tem linha para escolher: a versão é escrita. */
const versionOf = (draft: DestinationVersionDraft): string =>
  (draft.technology === OTHER || draft.line === OTHER ? draft.otherLine : draft.line).trim();

/** O que falta para registrar, em frases; vazio quando o pedido pode ir. */
export function destinationDraftMissing(draft: DestinationDraft): string[] {
  const missing: string[] = [];
  if (draft.versions.some((version) => technologyOf(version) === '' || versionOf(version) === '')) {
    missing.push('Escolha a tecnologia e a linha de cada versão candidata.');
  }
  const names = draft.versions.map((version) => technologyOf(version).toLowerCase()).filter((name) => name !== '');
  if (new Set(names).size !== names.length) missing.push('Cada tecnologia aparece uma vez só.');
  if (draft.rationale.trim() === '') missing.push('Escreva a justificativa: a versão mais recente não é presumida.');
  if (draft.discarded.some((item) => item.option.trim() === '' || item.reason.trim() === '')) {
    missing.push('Toda alternativa descartada leva o motivo.');
  }
  return missing;
}

const optional = (text: string): string | null => (text.trim() === '' ? null : text.trim());

/** O pedido leva só o que a pessoa escolheu ou escreveu: canal, suporte e fim de suporte o motor lê no catálogo. */
export function destinationRequest(draft: DestinationDraft): DestinationRecordRequest {
  return {
    versions: draft.versions.map((version) => ({ technology: technologyOf(version), version: versionOf(version) })),
    rationale: draft.rationale.trim(),
    constraints: {
      database: optional(draft.database),
      hosting: optional(draft.hosting),
      pipeline: optional(draft.pipeline)
    },
    discarded: draft.discarded.map((item) => ({ option: item.option.trim(), reason: item.reason.trim() })),
    destinationProjectId: optional(draft.projectId)
  };
}

type TechnologyOption = DestinationOptions['technologies'][number];

/** O rótulo de uma linha no seletor: o que o catálogo sabe dela, em texto. */
export function lineOptionLabel(technology: TechnologyOption, line: TechnologyOption['lines'][number]): string {
  const parts = [
    line.cycle,
    channelLabel(line.channel),
    supportStatus(line.status).label,
    `fim do suporte: ${dayLabel(line.eol)}`
  ];
  if (technology.recommended === line.cycle) parts.push('recomendada hoje');
  return parts.join(' · ');
}
