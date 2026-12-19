import catalogFixture from '@contracts/fixtures/engineering/catalog.json';
import { describe, expect, it } from 'vitest';

import { harnessCatalogSchema } from '@/shared/schema';

import { detectedStackIds, stackOptionsOf } from '../../domain/catalog-stacks';
import {
  countCatalogByKind,
  filterCatalogEntries,
  formatCatalogMeta,
  summarizeCatalog
} from '../../domain/catalog-filter';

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

describe('stacks da biblioteca', () => {
  it('lista as stacks que o catálogo tem, na ordem do produto, e separa o que vale para qualquer projeto', () => {
    expect(stackOptionsOf(catalog.entries).map((option) => option.id)).toEqual([
      'dotnet',
      'react',
      'angular',
      'javascript'
    ]);
    const general = filterCatalogEntries(catalog.entries, '', 'all', 'general');
    expect(general.every((entry) => entry.sheet.stacks.length === 0)).toBe(true);
    expect(general.map((entry) => entry.sheet.id)).toContain('mariliz.agent.verifier');
  });

  it('a stack escolhida e o tipo se combinam, e a contagem por tipo respeita a stack', () => {
    const skills = filterCatalogEntries(catalog.entries, '', 'skill', 'react');
    expect(skills.map((entry) => entry.sheet.id)).toEqual(['mariliz.skill.stack-react']);
    expect(countCatalogByKind(catalog.entries, '', 'react').rule).toBe(
      filterCatalogEntries(catalog.entries, '', 'rule', 'react').length
    );
  });

  it('traduz o que a descoberta achou para as stacks da biblioteca', () => {
    expect(detectedStackIds(['dotnet']).sort()).toEqual(['dotnet']);
    expect(detectedStackIds(['nextjs']).sort()).toEqual(['javascript', 'react']);
    expect(detectedStackIds(['angular', 'dotnet']).sort()).toEqual(['angular', 'dotnet', 'javascript']);
    expect(detectedStackIds(['node']).sort()).toEqual(['javascript', 'node']);
  });
});
