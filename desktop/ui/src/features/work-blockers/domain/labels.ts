import type { Tone } from '@/shared/components/ui';
import type { BlockerCategory, BlockerItem, BlockerReport } from '@/shared/schema';

export const CATEGORY: Record<BlockerCategory, { label: string; tone: Tone }> = {
  confirmed_block: { label: 'Bloqueio confirmado', tone: 'danger' },
  pending_dependency: { label: 'Dependência pendente', tone: 'warning' },
  validation_not_run: { label: 'Validação não executada', tone: 'info' },
  risk: { label: 'Risco', tone: 'neutral' },
  insufficient_info: { label: 'Informação insuficiente', tone: 'neutral' }
};

export const IMPACT: Record<BlockerItem['impact'], { label: string; tone: Tone }> = {
  high: { label: 'Alto', tone: 'danger' },
  medium: { label: 'Médio', tone: 'warning' },
  low: { label: 'Baixo', tone: 'neutral' }
};

const STATUS: Record<string, string> = {
  blocked: 'Bloqueado',
  pending: 'Pendente',
  not_run: 'Não executado',
  running: 'Em andamento',
  open: 'Em aberto'
};

export function statusLabel(status: string): string {
  return STATUS[status] ?? status;
}

const SOURCE: Record<string, string> = {
  document: 'Documento',
  pull_request: 'Pull request',
  task: 'Tarefa',
  harness: 'Harness',
  context: 'Contexto'
};

export function sourceLabel(item: BlockerItem): string {
  return SOURCE[item.evidence.source] ?? item.evidence.source;
}

/** Onde a pessoa confere: arquivo e linha, ou o nome da fonte. */
export function whereOf(item: BlockerItem): string {
  const { path, line, label } = item.evidence;
  return path ? (line ? `${path}:${line}` : path) : label;
}

export function scopeTitle(report: BlockerReport): string {
  const { context } = report;
  switch (report.scope) {
    case 'pull_request':
      return `Pull request #${context.pullRequest?.number ?? ''} (${context.git?.branch ?? ''})`;
    case 'branch':
      return `Branch ${context.git?.branch ?? ''}`;
    case 'default_branch':
      return 'Projeto (branch principal)';
    default:
      return 'Projeto';
  }
}

export const SOURCE_STATE: Record<BlockerReport['sources'][number]['state'], string> = {
  consulted: 'Consultada',
  unavailable: 'Indisponível',
  not_linked: 'Não vinculada',
  not_applicable: 'Não se aplica'
};

/** Só http(s): o link vem de uma fonte externa. */
export function safeHref(url: string | null): string | null {
  if (!url) return null;
  try {
    const parsed = new URL(url);
    return parsed.protocol === 'https:' || parsed.protocol === 'http:' ? parsed.href : null;
  } catch {
    return null;
  }
}
