import { describe, expect, it } from 'vitest';

import { cyclePath, cyclePattern, isWithin, paths } from './paths';

describe('isWithin', () => {
  it('vale para o próprio caminho e para tudo abaixo dele', () => {
    expect(isWithin('/gestao', '/gestao')).toBe(true);
    expect(isWithin('/gestao/assistente', '/gestao')).toBe(true);
  });

  it('não confunde um caminho que só começa com as mesmas letras', () => {
    expect(isWithin('/gestao-antiga', '/gestao')).toBe(false);
  });
});

describe('cyclePath', () => {
  it('monta o caminho da tarefa e protege a chave', () => {
    expect(paths.cycle).toBe('/ciclo');
    expect(cyclePattern).toBe('/ciclo/:key');
    expect(cyclePath('ABC-123')).toBe('/ciclo/ABC-123');
    expect(cyclePath('a/b?c')).toBe('/ciclo/a%2Fb%3Fc');
  });
});
