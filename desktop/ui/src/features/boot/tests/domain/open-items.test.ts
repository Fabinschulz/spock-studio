import bootHandoff from '@contracts/fixtures/boot/start-handoff.json';
import { describe, expect, it } from 'vitest';

import { bootResponseSchema, type BootRecord } from '@/shared/schema';

import { groupOpenItems, hiddenTaskId, offersOpenItems, taskGoal } from '../../domain/open-items';

const base = bootResponseSchema.parse(bootHandoff).boot;

function record(capabilityId: string, result: Partial<NonNullable<BootRecord['result']>>): BootRecord {
  return {
    ...base,
    intent: { ...base.intent!, capabilityId },
    result: { ...base.result!, ...result }
  };
}

describe('offersOpenItems', () => {
  it('mostra a lista quando a composição da tarefa já não manda abrir tela nenhuma', () => {
    expect(offersOpenItems(record('composite.task_to_development', { outcome: 'handoff', route: null }))).toBe(true);
  });

  it('não mostra enquanto o Spock ainda manda preparar o ambiente: a escolha da tarefa fica para depois', () => {
    expect(offersOpenItems(record('composite.task_to_development', { outcome: 'handoff', route: '/configurar' }))).toBe(
      false
    );
  });

  it('mostra a lista quando a pergunta foi sobre as tarefas abertas e foi respondida', () => {
    expect(offersOpenItems(record('management.open_items', { outcome: 'answered', route: null }))).toBe(true);
  });

  it('não mostra quando não há tarefa a escolher (a fonte não está sincronizada) nem em outras capacidades', () => {
    expect(offersOpenItems(record('management.open_items', { outcome: 'answered', route: '/integracoes' }))).toBe(
      false
    );
    expect(offersOpenItems(record('engineering.request', { outcome: 'handoff', route: null }))).toBe(false);
  });

  it('não mostra sem resultado', () => {
    expect(offersOpenItems({ ...base, result: null })).toBe(false);
  });
});

describe('groupOpenItems', () => {
  const item = (key: string, statusCategory: string, source = 'jira') => ({
    source,
    key,
    title: key,
    type: 'Story',
    status: statusCategory,
    statusCategory,
    priority: null,
    url: '',
    updatedAt: '2026-12-08T10:00:00Z',
    assignees: []
  });

  it('põe o que já anda antes do que falta fazer, e o que o provedor chama de outra coisa por último', () => {
    const groups = groupOpenItems([
      item('A-1', 'todo'),
      item('A-2', 'review'),
      item('A-3', 'inProgress'),
      item('A-4', 'todo')
    ]);

    expect(groups.map((group) => [group.label, group.items.map((entry) => entry.key)])).toEqual([
      ['Em andamento', ['A-3']],
      ['A fazer', ['A-1', 'A-4']],
      ['Outras', ['A-2']]
    ]);
  });

  it('não devolve grupo vazio', () => {
    expect(groupOpenItems([item('A-1', 'todo')]).map((group) => group.id)).toEqual(['todo']);
    expect(groupOpenItems([])).toEqual([]);
  });
});

describe('hiddenTaskId', () => {
  it('separa a mesma chave em projetos e fontes diferentes', () => {
    const jira = { source: 'jira', key: 'APP-1' };

    expect(hiddenTaskId('p-1', jira)).not.toBe(hiddenTaskId('p-2', jira));
    expect(hiddenTaskId('p-1', jira)).not.toBe(hiddenTaskId('p-1', { source: 'github', key: 'APP-1' }));
  });
});

describe('taskGoal', () => {
  it('leva a chave e o título para o pedido de engenharia', () => {
    expect(taskGoal({ key: 'APP-7', title: '  Cobrar frete  ' })).toBe('Atuar na tarefa APP-7: Cobrar frete');
  });

  it('corta um título longo', () => {
    const goal = taskGoal({ key: 'APP-7', title: 'x'.repeat(500) });

    expect(goal.length).toBeLessThan(230);
    expect(goal.endsWith('…')).toBe(true);
  });
});
