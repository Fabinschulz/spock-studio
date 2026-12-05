import type { Tone } from '@/shared/components';
import type { LocalModel, LocalModelsStatus } from '@/shared/schema';

export const LOCAL_CATEGORIES = [
  { id: 'coding', label: 'Código' },
  { id: 'general', label: 'Uso geral' }
] as const;

export type LocalCategory = (typeof LOCAL_CATEGORIES)[number]['id'];

const GB = 1_000_000_000;
const MB = 1_000_000;

/** Tamanho em GB com uma casa, ou em MB abaixo de 1 GB: é como o motor de modelos e as lojas contam. */
export function formatBytes(bytes: number): string {
  if (bytes >= GB) return `${(bytes / GB).toLocaleString('pt-BR', { maximumFractionDigits: 1 })} GB`;
  return `${Math.max(1, Math.round(bytes / MB)).toLocaleString('pt-BR')} MB`;
}

const FIT: Record<string, { label: string; tone: Tone }> = {
  fits: { label: 'Cabe nesta máquina', tone: 'success' },
  tight: { label: 'Cabe, mas justo', tone: 'warning' },
  'too-large': { label: 'Pesado para esta máquina', tone: 'danger' }
};

/** Sem leitura da máquina (`unknown`) não há o que afirmar: nenhum selo. */
export function describeFit(fit: string): { label: string; tone: Tone } | null {
  return FIT[fit] ?? null;
}

export function visibleModels(status: LocalModelsStatus, category: LocalCategory): LocalModel[] {
  return status.models.filter((model) => model.category === category);
}

export function isDownloading(status: LocalModelsStatus | null): boolean {
  return status?.models.some((model) => model.state === 'downloading') ?? false;
}

/** Porcentagem inteira do download; nulo enquanto o motor ainda não disse o tamanho total (início, verificação). */
export function pullPercent(pull: NonNullable<LocalModel['pull']>): number | null {
  if (pull.total <= 0) return null;
  return Math.min(100, Math.floor((pull.completed / pull.total) * 100));
}

export function pullText(pull: NonNullable<LocalModel['pull']>): string {
  const percent = pullPercent(pull);
  if (percent === null) return 'Preparando o download…';
  return `${formatBytes(pull.completed)} de ${formatBytes(pull.total)} · ${percent}%`;
}
