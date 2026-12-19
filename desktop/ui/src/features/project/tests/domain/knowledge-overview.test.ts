import knowledgeFixture from '@contracts/fixtures/engineering/knowledge.json';
import registryList from '@contracts/fixtures/engineering/knowledge-registry-list.json';
import { describe, expect, it } from 'vitest';

import { knowledgeRegistryListSchema, projectKnowledgeSchema, type ProjectKnowledge } from '@/shared/schema';

import {
  decisionSegments,
  summarizeApproved,
  summarizeIndex,
  summarizeSources,
  waitingCandidates
} from '../../domain/knowledge-overview';

const entries = knowledgeRegistryListSchema.parse(registryList).entries;
const knowledge = projectKnowledgeSchema.parse(knowledgeFixture);

describe('conhecimento aprovado', () => {
  it('conta válidos, aguardando e fora de uso (superado ou invalidado)', () => {
    expect(summarizeApproved(entries)).toEqual({ valid: 4, waiting: 1, closed: 2 });
    expect(summarizeApproved([])).toEqual({ valid: 0, waiting: 0, closed: 0 });
  });

  it('a fila traz só os candidatos, do mais antigo ao mais novo', () => {
    const older = { ...entries[1]!, id: 'kn-old', createdAt: '2026-11-01T10:00:00+00:00' };

    expect(waitingCandidates(entries).map((entry) => entry.id)).toEqual(['kn-000000000002']);
    expect(waitingCandidates([entries[1]!, older]).map((entry) => entry.id)).toEqual(['kn-old', 'kn-000000000002']);
  });
});

describe('fontes e índice', () => {
  it('conta as fontes autorizadas do total', () => {
    expect(summarizeSources(knowledge)).toEqual({ total: 0, authorized: 0 });
    const source = { providerName: 'GitHub', authorized: true } as ProjectKnowledge['external'][number];
    const other = { ...source, authorized: false };
    expect(summarizeSources({ ...knowledge, external: [source, other] })).toEqual({ total: 2, authorized: 1 });
  });

  it('resume o índice com os avisos e a última atualização, sem inventar o que não leu', () => {
    expect(summarizeIndex(knowledge)).toEqual({
      read: true,
      indexed: 1,
      allowed: 3,
      warnings: 2,
      lastRefreshAt: '2026-11-11T10:00:00+00:00'
    });
    const unread = summarizeIndex({ ...knowledge, indexState: 'runtimeStopped', lastRefresh: null });
    expect(unread.read).toBe(false);
    expect(unread.lastRefreshAt).toBeNull();
  });
});

describe('decisionSegments', () => {
  it('divide as decisões por estado do índice e o que sobra vira "sem leitura"', () => {
    expect(decisionSegments({ documents: 5, indexed: 3, outdated: 0, pending: 1 })).toEqual([
      { id: 'indexed', label: 'Indexadas', count: 3 },
      { id: 'pending', label: 'Pendentes', count: 1 },
      { id: 'unread', label: 'Sem leitura do índice', count: 1 }
    ]);
  });

  it('sem decisões não há segmento', () => {
    expect(decisionSegments({ documents: 0, indexed: 0, outdated: 0, pending: 0 })).toEqual([]);
  });
});
