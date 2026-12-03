import catalogFixture from '@contracts/fixtures/engineering/catalog.json';
import { describe, expect, it } from 'vitest';

import { harnessCatalogSchema } from '@/shared/schema';

import { countCatalogByKind, filterCatalogEntries, formatCatalogMeta, formatDatabasesMeta } from './catalog-filter';

const catalog = harnessCatalogSchema.parse(catalogFixture);

describe('filtro e meta da biblioteca / bancos', () => {
  it('a meta do cabeçalho é curta e estável', () => {
    expect(formatCatalogMeta(0, null)).toBe('Nenhuma capacidade');
    expect(formatCatalogMeta(12, true)).toBe('12 capacidades');
    expect(formatCatalogMeta(12, false)).toBe('12 no catálogo · Harness não aplicado');
    expect(formatDatabasesMeta(0)).toBe('Nenhum banco');
    expect(formatDatabasesMeta(1)).toBe('1 banco');
    expect(formatDatabasesMeta(3)).toBe('3 bancos');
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
});
