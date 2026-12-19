import { describe, expect, it } from 'vitest';

import type { HarnessStatus } from '@/shared/schema';

import { describeHarnessSummary, generalAreaGroups, harnessAreaGroups } from '../../domain/harness-areas';

const status = (overrides: Partial<HarnessStatus>): HarnessStatus =>
  ({
    applied: true,
    lockReadable: true,
    components: Array.from({ length: 4 }, (_, index) => ({ id: `c${index}` })),
    intact: 4,
    modified: 0,
    missing: 0,
    kept: 0,
    excluded: [],
    ...overrides
  }) as unknown as HarnessStatus;

describe('describeHarnessSummary', () => {
  it('sem leitura não diz nada: nunca um número que ela não confirmou', () => {
    expect(describeHarnessSummary(null)).toBeUndefined();
  });

  it('diz quando o Harness não foi aplicado e quando o lock não pôde ser lido', () => {
    expect(describeHarnessSummary(status({ applied: false }))).toBe('Ainda não aplicado');
    expect(describeHarnessSummary(status({ lockReadable: false }))).toBe('Lock ilegível');
  });

  it('conta o que pede atenção, somando modificado à mão e ausente', () => {
    expect(describeHarnessSummary(status({ modified: 1 }))).toBe('4 componentes · 1 pede atenção');
    expect(describeHarnessSummary(status({ modified: 1, missing: 1 }))).toBe('4 componentes · 2 pedem atenção');
    expect(describeHarnessSummary(status({}))).toBe('4 componentes íntegros');
  });
});

describe('áreas da lista lateral', () => {
  it('com projeto: o que foi aplicado e as capacidades', () => {
    const groups = harnessAreaGroups(null);
    expect(groups.map((group) => group.items.map((item) => item.id))).toEqual([
      ['components', 'revisions'],
      ['library', 'mcp', 'policy']
    ]);
  });

  it('sem projeto: só o que não depende dele', () => {
    expect(generalAreaGroups().flatMap((group) => group.items.map((item) => item.id))).toEqual(['library', 'policy']);
  });
});
