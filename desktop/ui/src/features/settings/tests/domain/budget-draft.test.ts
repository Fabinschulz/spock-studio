import { describe, expect, it } from 'vitest';

import type { ModelBudget } from '@/shared/schema';

import { describeRange, isWithinRange, positionInRange, readTokens, stepTokens } from '../../domain/budget-draft';

const budget: ModelBudget = {
  purpose: 'workflow',
  label: 'Fluxos de engenharia',
  description: 'Por execução.',
  tokens: 20000,
  defaultTokens: 20000,
  minTokens: 2000,
  maxTokens: 64000,
  isDefault: true
};

describe('teto de tokens · rascunho', () => {
  it('só um inteiro é um teto; separador de milhar e texto não são', () => {
    expect(readTokens(' 16000 ')).toBe(16000);
    expect(readTokens('20.000')).toBeNull();
    expect(readTokens('muito')).toBeNull();
    expect(readTokens('')).toBeNull();
  });

  it('a faixa vale nas duas pontas e recusa o que está fora', () => {
    expect(isWithinRange(2000, budget)).toBe(true);
    expect(isWithinRange(64000, budget)).toBe(true);
    expect(isWithinRange(1999, budget)).toBe(false);
    expect(isWithinRange(64001, budget)).toBe(false);
    expect(isWithinRange(null, budget)).toBe(false);
  });

  it('diz a faixa e o padrão por extenso', () => {
    expect(describeRange(budget)).toBe('De 2.000 a 64.000 tokens. Padrão: 20.000.');
  });

  it('os passos partem do digitado, ou do salvo se não for número, e não saem da faixa', () => {
    expect(stepTokens('20000', budget, 1)).toBe(21000);
    expect(stepTokens('20000', budget, -1)).toBe(19000);
    expect(stepTokens('abc', budget, 1)).toBe(21000);
    expect(stepTokens('2500', budget, -1)).toBe(2000);
    expect(stepTokens('63500', budget, 1)).toBe(64000);
  });

  it('situa o valor entre o mínimo e o máximo', () => {
    expect(positionInRange(2000, budget)).toBe(0);
    expect(positionInRange(64000, budget)).toBe(1);
    expect(positionInRange(33000, budget)).toBeCloseTo(0.5);
  });
});
