import type { OpenWorkItem } from '@/shared/schema';
import { foldText } from '@/shared/utils';

/** O tipo vem do provedor como texto livre, em qualquer idioma: aqui ele vira uma família para a tela destacar. */
export type TaskKind = 'bug' | 'feature' | 'task' | 'epic' | 'other';

export type PriorityLevel = 'critical' | 'high' | 'medium' | 'low' | 'none' | 'unknown';

export const TASK_KIND_LABEL: Record<TaskKind, string> = {
  bug: 'Bug',
  feature: 'Funcionalidade',
  task: 'Tarefa',
  epic: 'Épico',
  other: 'Outro tipo'
};

/** Plural para os números do resumo. */
export const TASK_KIND_PLURAL: Record<TaskKind, string> = {
  bug: 'Bugs',
  feature: 'Funcionalidades',
  task: 'Tarefas',
  epic: 'Épicos',
  other: 'Outros tipos'
};

/** Depois de quantos dias sem atualização a tarefa conta como parada. */
export const STALE_AFTER_DAYS = 30;

const DAY_MS = 86_400_000;

const KIND_WORDS: readonly { kind: TaskKind; words: readonly string[] }[] = [
  { kind: 'bug', words: ['bug', 'defeito', 'defect', 'erro', 'incidente', 'incident', 'falha', 'problema', 'hotfix'] },
  {
    kind: 'feature',
    words: ['story', 'historia', 'feature', 'funcionalidade', 'improvement', 'melhoria', 'enhancement', 'requisito']
  },
  { kind: 'epic', words: ['epic', 'epico'] },
  { kind: 'task', words: ['task', 'tarefa', 'sub-task', 'subtask', 'subtarefa', 'sub-tarefa', 'chore', 'spike'] }
];

export function taskKindOf(item: Pick<OpenWorkItem, 'type'>): TaskKind {
  const type = foldText(item.type).trim();
  if (!type) return 'other';
  // Por palavra inteira, para "Sub-task" não virar o que não é. Se o texto cita dois tipos ("Sub-task de bug"), a ordem da
  // tabela decide e o bug vem antes.
  const tokens = type.split(/[^a-z0-9]+/).filter(Boolean);
  const found = KIND_WORDS.find(({ words }) => words.some((word) => tokens.includes(word)));
  return found?.kind ?? 'other';
}

const PRIORITY_WORDS: readonly { level: PriorityLevel; words: readonly string[] }[] = [
  {
    level: 'critical',
    words: [
      'blocker',
      'bloqueador',
      'bloqueante',
      'critical',
      'critica',
      'critico',
      'highest',
      'urgent',
      'urgente',
      'maxima',
      'p0'
    ]
  },
  { level: 'high', words: ['high', 'alta', 'alto', 'major', 'maior', 'p1'] },
  { level: 'medium', words: ['medium', 'media', 'medio', 'normal', 'p2'] },
  { level: 'low', words: ['lowest', 'minima', 'low', 'baixa', 'baixo', 'minor', 'menor', 'trivial', 'p3', 'p4'] }
];

const PRIORITY_RANK: Record<PriorityLevel, number> = {
  critical: 4,
  high: 3,
  medium: 2,
  low: 1,
  unknown: 0,
  none: 0
};

export function priorityLevelOf(item: Pick<OpenWorkItem, 'priority'>): PriorityLevel {
  const priority = foldText(item.priority ?? '').trim();
  if (!priority) return 'none';
  const found = PRIORITY_WORDS.find(({ words }) => words.some((word) => priority === word));
  return found?.level ?? 'unknown';
}

/** Crítica e alta são o que a pessoa costuma querer ver primeiro. */
export const isHighPriority = (item: Pick<OpenWorkItem, 'priority'>): boolean => {
  const level = priorityLevelOf(item);
  return level === 'critical' || level === 'high';
};

/** Dias inteiros desde a última atualização, ou nulo quando a data não é legível: sem data não se inventa idade. */
export function daysSinceUpdate(item: Pick<OpenWorkItem, 'updatedAt'>, now: Date): number | null {
  const updated = Date.parse(item.updatedAt);
  if (Number.isNaN(updated)) return null;
  return Math.max(0, Math.floor((now.getTime() - updated) / DAY_MS));
}

export const isStale = (item: Pick<OpenWorkItem, 'updatedAt'>, now: Date): boolean => {
  const days = daysSinceUpdate(item, now);
  return days !== null && days >= STALE_AFTER_DAYS;
};

export const isUnassigned = (item: Pick<OpenWorkItem, 'assignees'>): boolean => item.assignees.length === 0;

/** O recorte que a pessoa escolhe no resumo: um tipo, ou um sinal de atenção. */
export type TaskFocus = { by: 'kind'; kind: TaskKind } | { by: 'highPriority' | 'unassigned' | 'stale' };

export function matchesFocus(item: OpenWorkItem, focus: TaskFocus | null, now: Date): boolean {
  if (focus === null) return true;
  switch (focus.by) {
    case 'kind':
      return taskKindOf(item) === focus.kind;
    case 'highPriority':
      return isHighPriority(item);
    case 'unassigned':
      return isUnassigned(item);
    case 'stale':
      return isStale(item, now);
  }
}

export function sameFocus(a: TaskFocus | null, b: TaskFocus | null): boolean {
  if (a === null || b === null) return a === b;
  return a.by === b.by && (a.by !== 'kind' || (b.by === 'kind' && a.kind === b.kind));
}

export interface TaskSummary {
  total: number;
  /** Só os tipos que têm tarefa, na ordem em que ajudam a decidir: bug, funcionalidade, tarefa, épico, outro. */
  kinds: { kind: TaskKind; count: number }[];
  highPriority: number;
  unassigned: number;
  stale: number;
}

const KIND_ORDER: readonly TaskKind[] = ['bug', 'feature', 'task', 'epic', 'other'];

/** Só contagens do que veio do provedor: nada de nota, risco ou estimativa que a fonte não tenha dado. */
export function summarizeTasks(items: readonly OpenWorkItem[], now: Date): TaskSummary {
  const counts = new Map<TaskKind, number>();
  for (const item of items) {
    const kind = taskKindOf(item);
    counts.set(kind, (counts.get(kind) ?? 0) + 1);
  }
  return {
    total: items.length,
    kinds: KIND_ORDER.filter((kind) => counts.has(kind)).map((kind) => ({ kind, count: counts.get(kind) ?? 0 })),
    highPriority: items.filter(isHighPriority).length,
    unassigned: items.filter(isUnassigned).length,
    stale: items.filter((item) => isStale(item, now)).length
  };
}

/** Prioridade mais alta primeiro e, na mesma prioridade, bug antes do resto; o que empata mantém a ordem da fonte. */
export function sortForDecision(items: readonly OpenWorkItem[]): OpenWorkItem[] {
  return items
    .map((item, index) => ({ item, index }))
    .sort(
      (a, b) =>
        PRIORITY_RANK[priorityLevelOf(b.item)] - PRIORITY_RANK[priorityLevelOf(a.item)] ||
        Number(taskKindOf(b.item) === 'bug') - Number(taskKindOf(a.item) === 'bug') ||
        a.index - b.index
    )
    .map(({ item }) => item);
}

/** "há 3 dias" / "hoje", para a linha e os detalhes. */
export function updatedAgo(days: number): string {
  if (days === 0) return 'atualizada hoje';
  return days === 1 ? 'atualizada há 1 dia' : `atualizada há ${days} dias`;
}
