import { beforeEach, describe, expect, it } from 'vitest';

import { markRunHandedOff, wasRunHandedOff } from './run-handoff-memory';

describe('memória da entrega ao agente', () => {
  beforeEach(() => window.localStorage.clear());

  it('lembra a execução entregue e só ela', () => {
    expect(wasRunHandedOff('run-1')).toBe(false);
    markRunHandedOff('run-1');
    expect(wasRunHandedOff('run-1')).toBe(true);
    expect(wasRunHandedOff('run-2')).toBe(false);
  });

  it('marcar duas vezes não duplica e guarda só as últimas 30', () => {
    markRunHandedOff('run-1');
    markRunHandedOff('run-1');
    expect(JSON.parse(window.localStorage.getItem('spock.run-handoffs.v1') ?? '[]')).toEqual(['run-1']);
    for (let index = 0; index < 35; index += 1) markRunHandedOff(`run-${index}`);
    expect(wasRunHandedOff('run-4')).toBe(false);
    expect(wasRunHandedOff('run-5')).toBe(true);
  });

  it('armazenamento corrompido vira "não entregue"', () => {
    window.localStorage.setItem('spock.run-handoffs.v1', '{não é json');
    expect(wasRunHandedOff('run-1')).toBe(false);
    window.localStorage.setItem('spock.run-handoffs.v1', JSON.stringify({ a: 1 }));
    expect(wasRunHandedOff('run-1')).toBe(false);
  });

  it('ignora execução sem id', () => {
    markRunHandedOff('');
    expect(window.localStorage.getItem('spock.run-handoffs.v1')).toBeNull();
  });
});
