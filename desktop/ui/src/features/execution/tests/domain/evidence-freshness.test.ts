import { describe, expect, it } from 'vitest';

import { freshnessLabel } from '../../domain/evidence-freshness';

describe('rótulo de frescor da evidência', () => {
  it('cada estado de arquivo do projeto tem o seu texto, sem dizer que mudou depois da execução', () => {
    expect(freshnessLabel('current', 'src/a.ts')).toBe('Ainda igual ao que o índice leu');
    expect(freshnessLabel('changed', 'src/a.ts')).toBe('Mudou depois de indexado');
    expect(freshnessLabel('missing', 'src/a.ts')).toBe('O arquivo não existe mais');
    expect(freshnessLabel('unknown', 'src/a.ts')).toBe('Não deu para conferir');
    for (const state of ['current', 'changed', 'missing', 'unknown'] as const)
      expect(freshnessLabel(state, 'src/a.ts')).not.toMatch(/execução/i);
  });

  it('evidência sem o dado e documento do motor sem conferência ficam sem rótulo', () => {
    expect(freshnessLabel(null, 'src/a.ts')).toBeNull();
    expect(freshnessLabel('unknown', '@reference/catalogo/backend.md')).toBeNull();
    expect(freshnessLabel('unknown', '@decision/d-1.md')).toBeNull();
  });
});
