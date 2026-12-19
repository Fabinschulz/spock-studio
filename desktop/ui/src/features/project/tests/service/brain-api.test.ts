import engineeringCatalog from '@contracts/fixtures/engineering/catalog.json';
import engineeringHarness from '@contracts/fixtures/engineering/harness.json';
import engineeringRevisions from '@contracts/fixtures/engineering/revisions.json';
import engineeringSeries from '@contracts/fixtures/engineering/knowledge-series.json';
import decisionList from '@contracts/fixtures/management/decision-list.json';
import registryList from '@contracts/fixtures/engineering/knowledge-registry-list.json';
import sharedList from '@contracts/fixtures/engineering/knowledge-shared-list.json';
import { describe, expect, it } from 'vitest';
import type { ZodType } from 'zod';

import type { EngineClient } from '@/shared/api';

import { readBrainContext } from '../../service/brain-api';

const ANSWERS: Record<string, unknown> = {
  'knowledge.registry.list': registryList,
  'knowledge.shared.list': sharedList,
  'decision.list': decisionList,
  'engineering.harness': engineeringHarness,
  'engineering.catalog': engineeringCatalog,
  'engineering.revisions': engineeringRevisions,
  'engineering.knowledge.series': engineeringSeries
};

const clientFailing = (failing: readonly string[]): EngineClient => ({
  request: async <T>(method: string, _params: Record<string, unknown>, schema: ZodType<T>) => {
    if (failing.includes(method)) throw new Error(`falhou ${method}`);
    return schema.parse(ANSWERS[method]);
  },
  onEvent: async () => () => undefined
});

describe('readBrainContext', () => {
  it('traz as sete leituras quando todas respondem', async () => {
    const context = await readBrainContext(clientFailing([]), 'p-1');
    expect(Object.values(context).every((value) => value !== null)).toBe(true);
    expect(context.harness?.components.length).toBeGreaterThan(0);
  });

  it.each(['engineering.harness', 'engineering.catalog', 'engineering.revisions'])(
    'a falha de %s não derruba as outras leituras',
    async (method) => {
      const context = await readBrainContext(clientFailing([method]), 'p-1');
      const nulls = Object.entries(context)
        .filter(([, value]) => value === null)
        .map(([key]) => key);
      expect(nulls).toEqual([
        { 'engineering.harness': 'harness', 'engineering.catalog': 'catalog', 'engineering.revisions': 'revisions' }[
          method
        ]
      ]);
    }
  );

  it('a falha da série de commits deixa só ela de fora', async () => {
    const context = await readBrainContext(clientFailing(['engineering.knowledge.series']), 'p-1');
    expect(context.series).toBeNull();
    expect(context.revisions).not.toBeNull();
    expect(context.registry).not.toBeNull();
  });

  it('a falha das leituras de antes não derruba as do Harness', async () => {
    const context = await readBrainContext(clientFailing(['knowledge.registry.list', 'decision.list']), 'p-1');
    expect(context.registry).toBeNull();
    expect(context.decisions).toBeNull();
    expect(context.harness).not.toBeNull();
    expect(context.catalog).not.toBeNull();
    expect(context.revisions).not.toBeNull();
  });
});
