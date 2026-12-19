import type { OpenWorkItem } from '@/shared/schema';
import { describe, expect, it } from 'vitest';

import { planInputOf } from '../../domain/plan-input';

const item = (over: Partial<OpenWorkItem> = {}): OpenWorkItem => ({
  source: 'jira',
  key: 'ABC-1',
  title: 'Corrigir o total',
  type: 'Bug',
  status: 'A fazer',
  statusCategory: 'todo',
  priority: 'Alta',
  url: '',
  updatedAt: '2026-12-09T12:00:00Z',
  assignees: [],
  ...over
});

describe('planInputOf', () => {
  it('leva só o que o tracker informou, sem completar nada', () => {
    expect(planInputOf(item())).toEqual({
      key: 'ABC-1',
      title: 'Corrigir o total',
      type: 'Bug',
      priority: 'Alta',
      status: 'A fazer',
      statusCategory: 'todo',
      text: '',
      labels: [],
      components: [],
      subtasks: [],
      links: [],
      criteria: []
    });
  });

  it('o ticket inteiro vira texto, ligações, pai, subtarefas e critérios linha a linha', () => {
    const input = planInputOf(
      item({
        description: 'Mexe em src/Billing/Invoice.cs.',
        parentKey: 'ABC-0',
        labels: ['billing'],
        components: ['faturamento'],
        subtasks: ['ABC-20'],
        links: [
          { type: 'Blocks', direction: 'outward', relation: 'blocks', key: 'ABC-3', title: null, status: 'To Do' }
        ],
        criteria: '- a nota sai com o total certo\n* o total é conferido\n3) e testado\n\n'
      })
    );

    expect(input).toMatchObject({ text: 'Mexe em src/Billing/Invoice.cs.', parentKey: 'ABC-0', subtasks: ['ABC-20'] });
    expect(input.links).toEqual([{ type: 'Blocks', direction: 'outward', key: 'ABC-3', status: 'To Do' }]);
    expect(input.criteria).toEqual(['a nota sai com o total certo', 'o total é conferido', 'e testado']);
  });

  it('"bloqueada por" que a lista de vínculos não trouxe entra como vínculo, sem duplicar o que já veio', () => {
    const input = planInputOf(
      item({
        blockedBy: ['ABC-8', 'ABC-9'],
        links: [
          { type: 'Blocks', direction: 'inward', relation: 'is blocked by', key: 'ABC-8', title: null, status: null }
        ]
      })
    );

    expect(input.links.map((link) => `${link.key}:${link.direction}`)).toEqual(['ABC-8:inward', 'ABC-9:inward']);
  });

  it('corta o que passaria do teto do motor em vez de derrubar o plano inteiro', () => {
    const input = planInputOf(
      item({ title: 'x'.repeat(500), type: 'y'.repeat(300), labels: Array.from({ length: 80 }, (_, i) => `l${i}`) })
    );

    expect(input.title).toHaveLength(300);
    expect(input.type).toHaveLength(100);
    expect(input.labels).toHaveLength(50);
  });
});
