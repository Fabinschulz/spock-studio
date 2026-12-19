import knowledgeFixture from '@contracts/fixtures/engineering/knowledge.json';
import { describe, expect, it } from 'vitest';

import type { ProjectKnowledge } from '@/shared/schema';
import { projectKnowledgeSchema } from '@/shared/schema';

import { DEFAULT_AREA, knowledgeAreaGroups } from '../../domain/knowledge-areas';

describe('knowledgeAreaGroups', () => {
  it('agrupa pela pergunta que a pessoa faz, e abre na visão geral', () => {
    const groups = knowledgeAreaGroups(null);

    expect(groups.map((group) => [group.label, group.items.map((item) => item.id)])).toEqual([
      ['O que o Spock sabe', ['overview', 'find', 'files', 'map']],
      ['Fontes e decisões', ['external', 'decisions']],
      ['Curadoria', ['approved', 'library']],
      ['Uso e rastreio', ['deliveries', 'search']]
    ]);
    expect(DEFAULT_AREA).toBe('overview');
  });

  it('sem leitura do conhecimento, os itens ficam só com o nome', () => {
    const details = knowledgeAreaGroups(null).flatMap((group) => group.items.map((item) => item.detail));

    expect(details.every((detail) => detail === undefined)).toBe(true);
  });

  it('com a leitura, traz só as contagens que o motor mandou', () => {
    const knowledge: ProjectKnowledge = projectKnowledgeSchema.parse(knowledgeFixture);
    const items = new Map(
      knowledgeAreaGroups(knowledge).flatMap((group) => group.items.map((item) => [item.id, item]))
    );

    expect(items.get('files')?.detail).toBe('3 arquivos · 1 no índice');
    expect(items.get('external')?.detail).toBe('0 vinculadas');
    expect(items.get('decisions')?.detail).toBe('0 decisões');
    expect(items.get('overview')?.detail).toBeUndefined();
  });

  it('chama a área da busca de histórico, porque é o que ela é', () => {
    const search = knowledgeAreaGroups(null)
      .flatMap((group) => group.items)
      .find((item) => item.id === 'search');

    expect(search?.label).toBe('Histórico de buscas');
  });
});
