import { describe, expect, it } from 'vitest';

import { runEffectText, runStateGlyph, runStateTone } from '../../domain/run-labels';

const base = { runId: 'run-1', kind: 'apply', state: 'completed', startedAt: '2026-11-04T10:00:00Z' };

describe('efeito de uma execução', () => {
  it('diz o que a execução fez no projeto', () => {
    expect(runEffectText({ ...base, changesApplied: true, reverted: false })).toBe('Alterações aplicadas');
    expect(runEffectText({ ...base, changesApplied: true, reverted: true })).toBe('Revertida depois');
  });

  it('terminada sem alterar nada, diz que nada foi alterado', () => {
    expect(runEffectText({ ...base, kind: 'validate', changesApplied: false, reverted: false })).toBe('Nada alterado');
  });

  it('ainda em andamento, o efeito é "Sem dado"', () => {
    expect(runEffectText({ ...base, state: 'running', changesApplied: false, reverted: false })).toBe('Sem dado');
  });
});

describe('forma e tom do estado', () => {
  it('cada estado tem uma forma própria, além da cor', () => {
    expect(runStateGlyph('completed')).toBe('done');
    expect(runStateGlyph('failed')).toBe('failed');
    expect(runStateGlyph('completed_with_limitations')).toBe('warning');
    expect(runStateTone('failed')).toBe('danger');
    expect(runStateTone('completed')).toBe('success');
  });

  it('um estado novo do motor cai em pendente e neutro', () => {
    expect(runStateGlyph('novo')).toBe('pending');
    expect(runStateTone('novo')).toBe('neutral');
  });
});
