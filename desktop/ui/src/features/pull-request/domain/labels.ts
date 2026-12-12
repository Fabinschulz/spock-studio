import type { Tone } from '@/shared/components/ui';
import type { InspectedCheck, InspectedComment, InspectedFile, InspectionGap } from '@/shared/schema';

const STATE: Record<string, { label: string; tone: Tone }> = {
  open: { label: 'Aberto', tone: 'info' },
  draft: { label: 'Rascunho', tone: 'neutral' },
  merged: { label: 'Mesclado', tone: 'success' },
  closed: { label: 'Fechado', tone: 'danger' }
};

export function stateChip(state: string): { label: string; tone: Tone } {
  return STATE[state] ?? { label: state, tone: 'neutral' };
}

/** O que o check diz de si: concluído com o resultado, ou ainda na fila/rodando. Um resultado desconhecido aparece como veio. */
export function checkOutcome(check: Pick<InspectedCheck, 'status' | 'conclusion'>): { label: string; tone: Tone } {
  if (check.status !== 'completed') {
    return check.status === 'queued' ? { label: 'Na fila', tone: 'neutral' } : { label: 'Rodando', tone: 'info' };
  }
  switch (check.conclusion) {
    case 'success':
      return { label: 'Passou', tone: 'success' };
    case 'failure':
    case 'timed_out':
    case 'startup_failure':
      return { label: check.conclusion === 'failure' ? 'Falhou' : 'Estourou o tempo', tone: 'danger' };
    case 'cancelled':
      return { label: 'Cancelado', tone: 'warning' };
    case 'action_required':
      return { label: 'Pede ação', tone: 'warning' };
    case 'neutral':
      return { label: 'Neutro', tone: 'neutral' };
    case 'skipped':
      return { label: 'Pulado', tone: 'neutral' };
    default:
      return { label: check.conclusion ?? 'Sem resultado', tone: 'neutral' };
  }
}

export function reviewLabel(state: string): { label: string; tone: Tone } {
  switch (state) {
    case 'APPROVED':
      return { label: 'Aprovou', tone: 'success' };
    case 'CHANGES_REQUESTED':
      return { label: 'Pediu mudanças', tone: 'danger' };
    case 'DISMISSED':
      return { label: 'Revisão dispensada', tone: 'neutral' };
    case 'COMMENTED':
      return { label: 'Comentou', tone: 'neutral' };
    default:
      return { label: state, tone: 'neutral' };
  }
}

const FILE_STATUS: Record<string, string> = {
  added: 'Novo',
  modified: 'Alterado',
  removed: 'Removido',
  renamed: 'Renomeado',
  copied: 'Copiado',
  changed: 'Modo alterado',
  unchanged: 'Sem mudança'
};

export function fileStatusLabel(status: string): string {
  return FILE_STATUS[status] ?? status;
}

/** Por que o diff de um arquivo não está inteiro na tela, ou `null` quando está. */
export function patchNote(file: Pick<InspectedFile, 'patch' | 'truncated' | 'patchOmitted'>): string | null {
  if (file.patchOmitted) return 'O GitHub não enviou o diff deste arquivo (binário ou grande demais).';
  if (file.patch === null)
    return 'O diff deste arquivo não coube no limite do Spock. Abra o pull request no GitHub para vê-lo.';
  if (file.truncated) return 'O diff foi cortado no limite do Spock. Abra o pull request no GitHub para ver o resto.';
  return null;
}

const SECTION: Record<InspectionGap['section'], string> = {
  commits: 'Commits',
  files: 'Arquivos',
  checks: 'Checks',
  reviews: 'Revisões',
  comments: 'Comentários'
};

export function gapTitle(gap: InspectionGap): string {
  return `${SECTION[gap.section]} não lidos`;
}

export interface CommentGroups {
  /** Presos a uma linha do diff, por arquivo, na ordem em que o arquivo aparece pela primeira vez. */
  inline: { path: string; comments: InspectedComment[] }[];
  /** O texto das revisões e a conversa geral. */
  conversation: InspectedComment[];
}

export function groupComments(comments: readonly InspectedComment[]): CommentGroups {
  const byPath = new Map<string, InspectedComment[]>();
  const conversation: InspectedComment[] = [];
  for (const comment of comments) {
    if (comment.kind === 'inline' && comment.path) {
      const list = byPath.get(comment.path) ?? [];
      list.push(comment);
      byPath.set(comment.path, list);
    } else conversation.push(comment);
  }
  return { inline: [...byPath].map(([path, list]) => ({ path, comments: list })), conversation };
}

/** Uma data ISO em dia e hora locais; o que não for data volta como veio, sem quebrar a tela. */
export function formatWhen(iso: string | null): string | null {
  if (!iso) return null;
  const date = new Date(iso);
  return Number.isNaN(date.getTime()) ? iso : date.toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' });
}

/** O endereço só vale como link se for https; o motor já filtra, mas a tela não confia em texto de terceiros. */
export function safeHref(url: string | null): string | null {
  if (!url) return null;
  try {
    return new URL(url).protocol === 'https:' ? url : null;
  } catch {
    return null;
  }
}
