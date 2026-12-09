import catalogFixture from '@contracts/fixtures/engineering/catalog.json';
import { describe, expect, it } from 'vitest';

import { harnessCatalogSchema } from '@/shared/schema';

import { countCatalogByKind, filterCatalogEntries, formatCatalogMeta, summarizeCatalog } from './catalog-filter';

const catalog = harnessCatalogSchema.parse(catalogFixture);

describe('filtro e meta da biblioteca', () => {
  it('a meta do cabeçalho é curta e estável', () => {
    expect(formatCatalogMeta(0, null)).toBe('Nenhuma capacidade');
    expect(formatCatalogMeta(12, true)).toBe('12 capacidades');
    expect(formatCatalogMeta(12, false)).toBe('12 no catálogo · Harness não aplicado');
  });

  it('filtra por tipo e por texto do título', () => {
    const agents = filterCatalogEntries(catalog.entries, '', 'agent');
    expect(agents.every((entry) => entry.sheet.kind === 'agent')).toBe(true);
    expect(agents.length).toBeGreaterThan(0);

    const byName = filterCatalogEntries(catalog.entries, 'verificador', 'all');
    expect(byName.some((entry) => entry.sheet.title.includes('verificador'))).toBe(true);
  });

  it('as contagens dos chips respeitam a busca', () => {
    const counts = countCatalogByKind(catalog.entries, '');
    expect(counts.all).toBe(catalog.entries.length);
    expect(counts.agent).toBe(filterCatalogEntries(catalog.entries, '', 'agent').length);
  });

  it('o resumo conta só o que a presença e o estado dizem', () => {
    const modified = catalog.entries.map((entry) =>
      entry.sheet.id === 'mariliz.agent.code-reviewer' ? { ...entry, state: 'modified' } : entry
    );
    const summary = summarizeCatalog(modified);

    expect(summary.total).toBe(catalog.entries.length);
    expect(summary.applied).toBe(catalog.entries.filter((entry) => entry.presence === 'applied').length);
    expect(summary.modified).toBe(1);
    expect(summary.excluded).toBe(1);
    expect(summary.applied + summary.notApplied + summary.excluded).toBe(summary.total);
  });
});
