import { describe, expect, it } from 'vitest';

import type { ProjectKnowledge } from '@/shared/schema';

import { knowledgeProblems } from '../../domain/knowledge-text';

const knowledge = (overrides: Partial<ProjectKnowledge> = {}): ProjectKnowledge => ({
  projectId: 'p1',
  inspectedAt: '2026-12-08T12:00:00Z',
  include: [],
  exclude: [],
  allowed: 3,
  files: [
    { path: 'src/App.cs', chars: 100, state: 'outdated' },
    { path: 'src/Db.cs', chars: 100, state: 'pending' },
    { path: 'README.md', chars: 100, state: 'indexed' }
  ],
  excluded: [],
  indexState: 'read',
  indexed: 1,
  outdated: 1,
  pending: 1,
  orphaned: 0,
  external: [],
  memory: { documents: 0, indexed: 0, outdated: 0, pending: 0 },
  cut: { count: 0, maxChars: 20000, examples: [] },
  lastRefresh: null,
  ...overrides
});

describe('knowledgeProblems', () => {
  it('índice em dia não tem problema nenhum', () => {
    expect(knowledgeProblems(knowledge({ outdated: 0, pending: 0 }))).toEqual([]);
  });

  it('um item por assunto, com os arquivos que o motor citou', () => {
    const problems = knowledgeProblems(knowledge());

    expect(problems.map((problem) => problem.id)).toEqual(['outdated', 'pending']);
    expect(problems[0]).toEqual({
      id: 'outdated',
      text: '1 arquivo mudou desde a indexação',
      files: [{ path: 'src/App.cs' }],
      total: 1
    });
    expect(problems[1]?.files).toEqual([{ path: 'src/Db.cs' }]);
  });

  it('índice não lido vem primeiro e diz por quê', () => {
    const [first] = knowledgeProblems(knowledge({ indexState: 'failed', outdated: 0, pending: 0 }));

    expect(first?.id).toBe('index');
    expect(first?.text).toMatch(/não respondeu à consulta do índice/);
  });

  it('arquivo acima do teto vira um problema sem repetir os exemplos no texto', () => {
    const problems = knowledgeProblems(
      knowledge({ outdated: 0, pending: 0, cut: { count: 2, maxChars: 20000, examples: ['a.md', 'b.md'] } })
    );

    expect(problems).toHaveLength(1);
    expect(problems[0]?.text).toBe('2 arquivos passam de 20.000 caracteres e só o começo deles está na busca.');
    expect(problems[0]?.files).toEqual([{ path: 'a.md' }, { path: 'b.md' }]);
    expect(problems[0]?.total).toBe(2);
  });

  it('fonte mudada que ficou fora da última atualização também conta', () => {
    const problems = knowledgeProblems(
      knowledge({
        outdated: 0,
        pending: 0,
        lastRefresh: {
          projectId: 'p1',
          refreshedAt: '2026-12-08T11:00:00Z',
          outcome: 'partial',
          sources: 5,
          valid: true,
          documents: 3,
          chunks: 7,
          updated: 1,
          removed: 0,
          pending: 2,
          truncated: 0
        }
      })
    );

    expect(problems.map((problem) => problem.text)).toEqual(['2 fontes mudadas ainda estão fora do índice']);
  });
});
