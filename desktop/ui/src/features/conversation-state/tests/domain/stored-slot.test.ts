import { beforeEach, describe, expect, it } from 'vitest';

import {
  closedCyclesSlot,
  cycleOwnerSlot,
  draftSlot,
  followedCycleSlot,
  taskRequestSlot
} from '../../domain/conversation-slots';
import { loadSlot, saveSlot } from '../../domain/stored-slot';

const NOW = Date.parse('2026-12-17T12:00:00Z');
const HOUR = 60 * 60 * 1000;
const cycle = { targets: [{ key: 'APP-1', blockedBy: null }], active: 'APP-1', runId: 'run-1' };

function plant(namespace: string, value: unknown) {
  window.localStorage.setItem(`spock.home.${namespace}`, typeof value === 'string' ? value : JSON.stringify(value));
}

describe('loadSlot / saveSlot', () => {
  beforeEach(() => window.localStorage.clear());

  it('o que foi guardado volta igual, por projeto', () => {
    saveSlot(followedCycleSlot, 'p-1', cycle, NOW);

    expect(loadSlot(followedCycleSlot, 'p-1', NOW + HOUR)).toEqual(cycle);
    expect(loadSlot(followedCycleSlot, 'p-2', NOW + HOUR)).toBeNull();
  });

  it('guardar nulo apaga só aquele projeto e deixa a chave limpa quando não sobra nenhum', () => {
    saveSlot(followedCycleSlot, 'p-1', cycle, NOW);
    saveSlot(followedCycleSlot, 'p-2', cycle, NOW);

    saveSlot(followedCycleSlot, 'p-1', null, NOW);
    expect(loadSlot(followedCycleSlot, 'p-1', NOW)).toBeNull();
    expect(loadSlot(followedCycleSlot, 'p-2', NOW)).toEqual(cycle);

    saveSlot(followedCycleSlot, 'p-2', null, NOW);
    expect(window.localStorage.getItem('spock.home.cycle')).toBeNull();
  });

  it('passada a validade, o que foi guardado deixa de valer', () => {
    saveSlot(taskRequestSlot, 'p-1', { goal: 'Atuar na tarefa APP-2' }, NOW);

    expect(loadSlot(taskRequestSlot, 'p-1', NOW + 23 * HOUR)).toEqual({ goal: 'Atuar na tarefa APP-2' });
    expect(loadSlot(taskRequestSlot, 'p-1', NOW + 25 * HOUR)).toBeNull();
  });

  it('um valor "do futuro" (relógio mudado) não vale para sempre', () => {
    saveSlot(draftSlot, 'p-1', 'rascunho', NOW + 10 * 24 * HOUR);

    expect(loadSlot(draftSlot, 'p-1', NOW)).toBeNull();
  });

  it.each([
    ['texto que não é JSON', '{{{ não é json'],
    ['JSON que não é um objeto', '[1,2,3]'],
    ['JSON nulo', 'null'],
    ['o projeto com um valor que não é objeto', { 'p-1': 'quebrado' }],
    ['o projeto sem instante', { 'p-1': { value: cycle } }],
    ['o projeto com instante que não é número', { 'p-1': { savedAt: 'ontem', value: cycle } }],
    ['o valor com o formato errado', { 'p-1': { savedAt: NOW, value: { targets: 'nenhuma', active: 1 } } }],
    ['um acompanhamento sem tarefas', { 'p-1': { savedAt: NOW, value: { targets: [], active: 'APP-1' } } }],
    ['uma tarefa aberta fora do plano', { 'p-1': { savedAt: NOW, value: { ...cycle, active: 'OUTRA-9' } } }]
  ])('dado corrompido nunca lança nem volta: %s', (_name, stored) => {
    plant('cycle', stored);

    expect(loadSlot(followedCycleSlot, 'p-1', NOW)).toBeNull();
  });

  it('um projeto estragado não leva os outros junto', () => {
    plant('cycle', { 'p-1': 'quebrado', 'p-2': { savedAt: NOW, value: cycle } });

    expect(loadSlot(followedCycleSlot, 'p-1', NOW)).toBeNull();
    expect(loadSlot(followedCycleSlot, 'p-2', NOW)).toEqual(cycle);
  });

  it('sem armazenamento, ler devolve nada e guardar não lança', () => {
    expect(loadSlot(followedCycleSlot, 'p-1', NOW, null)).toBeNull();
    expect(() => saveSlot(followedCycleSlot, 'p-1', cycle, NOW, null)).not.toThrow();
  });

  it('armazenamento cheio ou bloqueado não derruba quem guarda', () => {
    const full = {
      getItem: () => null,
      setItem: () => {
        throw new Error('QuotaExceededError');
      },
      removeItem: () => undefined
    } as unknown as Storage;

    expect(() => saveSlot(followedCycleSlot, 'p-1', cycle, NOW, full)).not.toThrow();
  });
});

describe('o formato de cada pedaço guardado', () => {
  beforeEach(() => window.localStorage.clear());

  it('o pedido da tarefa descarta campos que não conhece e exige o objetivo', () => {
    expect(taskRequestSlot.parse({ goal: 'Fazer', taskType: 'Story', bootId: 'b-1', lixo: 1 })).toEqual({
      goal: 'Fazer',
      taskType: 'Story',
      bootId: 'b-1'
    });
    expect(taskRequestSlot.parse({ goal: '' })).toBeNull();
    expect(taskRequestSlot.parse({ taskType: 'Story' })).toBeNull();
    expect(taskRequestSlot.parse('Fazer')).toBeNull();
  });

  it('o rascunho em branco ou enorme não é guardado', () => {
    expect(draftSlot.parse('   ')).toBeNull();
    expect(draftSlot.parse('x'.repeat(20_001))).toBeNull();
    expect(draftSlot.parse(42)).toBeNull();
    expect(draftSlot.parse('Liste as tarefas')).toBe('Liste as tarefas');
  });

  it('o dono do ciclo é um texto não vazio', () => {
    expect(cycleOwnerSlot.parse('ses-1')).toBe('ses-1');
    expect(cycleOwnerSlot.parse('')).toBeNull();
    expect(cycleOwnerSlot.parse({})).toBeNull();
  });

  it('as tarefas que a pessoa fechou: números por chave, e as vencidas saem', () => {
    const now = Date.now();
    const long = 8 * 24 * HOUR;

    expect(closedCyclesSlot.parse({ 'APP-1': now, 'APP-2': now - long })).toEqual({ 'APP-1': now });
    expect(closedCyclesSlot.parse({ 'APP-1': 'ontem' })).toBeNull();
    expect(closedCyclesSlot.parse(['APP-1'])).toBeNull();
  });
});
