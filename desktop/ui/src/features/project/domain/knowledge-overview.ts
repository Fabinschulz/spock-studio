import type { KnowledgeMemory, KnowledgeView, ProjectKnowledge } from '@/shared/schema';

import { knowledgeProblems } from './knowledge-text';

export interface ApprovedSummary {
  valid: number;
  waiting: number;
  /** Superado ou invalidado: já não chega ao contexto dos agentes. */
  closed: number;
}

/** O conhecimento aprovado por estado de decisão; um estado que o motor ainda não tem não entra em nenhuma conta. */
export function summarizeApproved(entries: readonly KnowledgeView[]): ApprovedSummary {
  const count = (test: (entry: KnowledgeView) => boolean) => entries.filter(test).length;
  return {
    valid: count((entry) => entry.state === 'valid'),
    waiting: count((entry) => entry.state === 'candidate'),
    closed: count((entry) => entry.state === 'superseded' || entry.state === 'invalidated')
  };
}

/** Os candidatos esperando decisão, do mais antigo ao mais novo: o que espera há mais tempo aparece primeiro. */
export function waitingCandidates(entries: readonly KnowledgeView[]): KnowledgeView[] {
  return entries
    .filter((entry) => entry.state === 'candidate')
    .sort((a, b) => Date.parse(a.createdAt) - Date.parse(b.createdAt));
}

export interface SourcesSummary {
  total: number;
  authorized: number;
}

export function summarizeSources(knowledge: ProjectKnowledge): SourcesSummary {
  return {
    total: knowledge.external.length,
    authorized: knowledge.external.filter((source) => source.authorized).length
  };
}

export interface IndexSummary {
  /** Sem leitura do índice não há número de indexados: a tela diz isso em vez de mostrar zero. */
  read: boolean;
  indexed: number;
  allowed: number;
  warnings: number;
  lastRefreshAt: string | null;
}

export function summarizeIndex(knowledge: ProjectKnowledge): IndexSummary {
  return {
    read: knowledge.indexState === 'read',
    indexed: knowledge.indexed,
    allowed: knowledge.allowed,
    warnings: knowledgeProblems(knowledge).length,
    lastRefreshAt: knowledge.lastRefresh?.refreshedAt ?? null
  };
}

export interface DecisionSegment {
  id: 'indexed' | 'outdated' | 'pending' | 'unread';
  label: string;
  count: number;
}

/**
 * Como as decisões registradas estão no índice. O que o motor não classificou (índice não lido, por exemplo) vira
 * "Sem leitura do índice", para a barra sempre somar o total de decisões.
 */
export function decisionSegments(memory: KnowledgeMemory): DecisionSegment[] {
  const classified = memory.indexed + memory.outdated + memory.pending;
  const segments: DecisionSegment[] = [
    { id: 'indexed', label: 'Indexadas', count: memory.indexed },
    { id: 'outdated', label: 'Desatualizadas', count: memory.outdated },
    { id: 'pending', label: 'Pendentes', count: memory.pending },
    { id: 'unread', label: 'Sem leitura do índice', count: Math.max(0, memory.documents - classified) }
  ];
  return segments.filter((segment) => segment.count > 0);
}
