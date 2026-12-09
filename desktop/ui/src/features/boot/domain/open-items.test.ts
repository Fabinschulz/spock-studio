import bootHandoff from '@contracts/fixtures/boot/start-handoff.json';
import { describe, expect, it } from 'vitest';

import { bootResponseSchema, type BootRecord } from '@/shared/schema';

import { offersOpenItems, taskGoal } from './open-items';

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
