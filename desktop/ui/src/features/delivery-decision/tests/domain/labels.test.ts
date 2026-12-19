import { describe, expect, it } from 'vitest';

import { parseEvidence } from '../../domain/labels';

describe('parseEvidence', () => {
  it('separa arquivo de critério, uma referência por linha, e ignora linhas vazias', () => {
    expect(parseEvidence('src/frete.ts\n\n  Critério de limite  \nsrc\\win.cs')).toEqual([
      { kind: 'file', ref: 'src/frete.ts' },
      { kind: 'criterion', ref: 'Critério de limite' },
      { kind: 'file', ref: 'src\\win.cs' }
    ]);
  });
});
