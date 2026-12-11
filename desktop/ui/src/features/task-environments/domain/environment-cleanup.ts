import type { CleanupOutcome, CleanupPlan } from '@/shared/schema';

export const DEFAULT_IDLE_DAYS = 14;
/** Os valores do seletor; o motor aceita de 1 a 3650, mas escolher entre poucos é o que a pessoa precisa. */
export const IDLE_DAYS_OPTIONS: readonly number[] = [7, 14, 30, 60, 90, 180, 365];
/** O limite do motor por pedido de limpeza (ambientes e clones juntos). */
export const MAX_BATCH = 50;

export type ItemKind = 'workspace' | 'clone';

/** O que a pessoa marcou. Ambientes e clones têm identificadores de famílias diferentes, por isso dois conjuntos. */
export interface Selection {
  readonly workspaces: ReadonlySet<string>;
  readonly clones: ReadonlySet<string>;
}

export const EMPTY_SELECTION: Selection = { workspaces: new Set(), clones: new Set() };

export function selectedCount(selection: Selection): number {
  return selection.workspaces.size + selection.clones.size;
}

export function isSelected(selection: Selection, kind: ItemKind, id: string): boolean {
  return (kind === 'workspace' ? selection.workspaces : selection.clones).has(id);
}

/** Marca ou desmarca. Passar do limite do motor não marca: a lista pede menos itens por vez, em vez de recusar na hora de limpar. */
export function toggleItem(selection: Selection, kind: ItemKind, id: string): Selection {
  const current = kind === 'workspace' ? selection.workspaces : selection.clones;
  const next = new Set(current);
  if (next.has(id)) next.delete(id);
  else if (selectedCount(selection) >= MAX_BATCH) return selection;
  else next.add(id);
  return kind === 'workspace' ? { ...selection, workspaces: next } : { ...selection, clones: next };
}

/** Tudo o que o plano oferece, até o limite do motor; os ambientes vêm antes dos clones. */
export function selectAll(plan: CleanupPlan): Selection {
  const workspaces = plan.workspaces.slice(0, MAX_BATCH).map((item) => item.workspaceId);
  const clones = plan.clones.slice(0, MAX_BATCH - workspaces.length).map((item) => item.cloneId);
  return { workspaces: new Set(workspaces), clones: new Set(clones) };
}

export function offeredCount(plan: CleanupPlan): number {
  return plan.workspaces.length + plan.clones.length;
}

export function allSelected(selection: Selection, plan: CleanupPlan): boolean {
  const offered = offeredCount(plan);
  return offered > 0 && selectedCount(selection) === Math.min(offered, MAX_BATCH);
}

/** Um plano novo pode não oferecer mais o que estava marcado (saiu, mudou ou passou a ter o que perder): isso desmarca. */
export function pruneSelection(selection: Selection, plan: CleanupPlan): Selection {
  const workspaces = new Set(plan.workspaces.map((item) => item.workspaceId));
  const clones = new Set(plan.clones.map((item) => item.cloneId));
  return {
    workspaces: new Set([...selection.workspaces].filter((id) => workspaces.has(id))),
    clones: new Set([...selection.clones].filter((id) => clones.has(id)))
  };
}

export function plural(count: number, one: string, many: string): string {
  return `${count} ${count === 1 ? one : many}`;
}

/** Há quanto tempo está parado. Zero não diz nada: o motor usa 0 quando não sabe a data. */
export function idleText(days: number): string | null {
  if (days <= 0) return null;
  return `parado há ${plural(days, 'dia', 'dias')}`;
}

export function workspaceLabel(item: { projectName: string; branch: string }): string {
  return `${item.projectName}: ${item.branch}`;
}

export function cloneLabel(repository: string | null): string {
  return repository ?? 'Clone sem repositório identificado';
}

/** O que vai ser apagado, dito antes de a pessoa confirmar. */
export function confirmationText(selection: Selection): string {
  const environments = selection.workspaces.size;
  const clones = selection.clones.size;
  const parts: string[] = [];
  if (environments > 0) {
    parts.push(
      `${plural(environments, 'ambiente de tarefa', 'ambientes de tarefa')}: a pasta de trabalho e a branch local de cada um saem. O trabalho já está no servidor e um registro do descarte fica guardado como evidência.`
    );
  }
  if (clones > 0) {
    parts.push(
      `${plural(clones, 'clone', 'clones')}: a cópia do repositório que o Spock baixou sai da pasta de dados dele. Se uma tarefa precisar dela de novo, o Spock baixa outra.`
    );
  }
  const sentences = parts.map((part, index) => `${index === 0 ? 'Vai apagar' : 'Vai apagar também'} ${part}`);
  return `${sentences.join(' ')} A pasta original do seu projeto não é tocada. Depois de apagar, não dá para desfazer.`;
}

export interface OutcomeRow {
  id: string;
  kind: ItemKind;
  label: string;
  removed: boolean;
  reason: string | null;
}

export interface OutcomeView {
  rows: OutcomeRow[];
  removed: number;
  kept: number;
}

/** O resultado com os nomes que a pessoa viu na lista, que só o plano de antes da limpeza sabe. */
export function describeOutcome(outcome: CleanupOutcome, plan: CleanupPlan): OutcomeView {
  const labels = new Map<string, string>();
  for (const item of plan.workspaces) labels.set(`workspace:${item.workspaceId}`, workspaceLabel(item));
  for (const item of plan.clones) labels.set(`clone:${item.cloneId}`, item.repository);
  const rows = outcome.results.map((result) => ({
    id: result.id,
    kind: result.kind,
    label: labels.get(`${result.kind}:${result.id}`) ?? result.id,
    removed: result.removed,
    reason: result.reason
  }));
  const removed = rows.filter((row) => row.removed).length;
  return { rows, removed, kept: rows.length - removed };
}

export function outcomeSummary(view: OutcomeView): string {
  if (view.kept === 0) return `${plural(view.removed, 'item saiu', 'itens saíram')}.`;
  if (view.removed === 0) return 'Nada foi apagado. Veja o motivo de cada item abaixo.';
  return `${plural(view.removed, 'item saiu', 'itens saíram')} e ${plural(view.kept, 'ficou', 'ficaram')}. Veja o motivo abaixo.`;
}

export function emptyText(plan: CleanupPlan): string {
  const days = plural(plan.minIdleDays, 'dia', 'dias');
  if (plan.recent === 1) return `1 ambiente foi mexido há menos de ${days} e fica como está.`;
  if (plan.recent > 1) return `${plan.recent} ambientes foram mexidos há menos de ${days} e ficam como estão.`;
  return `Um ambiente aparece aqui quando passa de ${days} sem mexida.`;
}
