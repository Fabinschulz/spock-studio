import { describe, expect, it } from 'vitest';

import { homeStatusOf } from '../../home-status/home-status';

const ready = { harness: true, model: true, agent: null, connections: true };

describe('homeStatusOf', () => {
  it('sem projeto aberto, não diz nada sobre prontidão', () => {
    expect(homeStatusOf(ready, false, 0)).toEqual({ label: 'Sem projeto', tone: 'muted' });
  });

  it('só diz conectado com tudo confirmado pelo motor', () => {
    expect(homeStatusOf(ready, true, 0)).toEqual({ label: 'Projeto conectado', tone: 'ok' });
  });

  it('um agente da IDE vale como maneira de usar IA', () => {
    expect(homeStatusOf({ ...ready, model: false, agent: true }, true, 0).tone).toBe('ok');
  });

  it('enquanto algo ainda é conferido, diz isso em vez de supor', () => {
    expect(homeStatusOf({ ...ready, harness: null }, true, 0)).toEqual({ label: 'Conferindo', tone: 'muted' });
    expect(homeStatusOf({ ...ready, model: null, agent: null }, true, 0).label).toBe('Conferindo');
    expect(homeStatusOf({ ...ready, connections: null }, true, 0).label).toBe('Conferindo');
  });

  it('falta algo ou há conexão pedindo atenção: avisa que falta configurar', () => {
    expect(homeStatusOf({ ...ready, harness: false }, true, 0)).toEqual({ label: 'Falta configurar', tone: 'warn' });
    expect(homeStatusOf({ ...ready, model: false, agent: false }, true, 0).tone).toBe('warn');
    expect(homeStatusOf({ ...ready, connections: false }, true, 0).tone).toBe('warn');
    expect(homeStatusOf(ready, true, 2).tone).toBe('warn');
  });
});
