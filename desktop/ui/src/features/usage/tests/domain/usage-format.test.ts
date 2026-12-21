import { describe, expect, it } from 'vitest';

import { formatCount, shareLabel, sharePercent, totalTokens } from '../../domain/usage-format';

describe('formatação do uso de modelos', () => {
  it('separa os milhares à moda brasileira', () => {
    expect(formatCount(7000)).toBe('7.000');
    expect(formatCount(0)).toBe('0');
  });

  it('soma entrada e saída', () => {
    expect(totalTokens({ inputTokens: 1700, outputTokens: 400 })).toBe(2100);
  });

  it('a parte é inteira, de 0 a 100, e dividir por zero é nenhuma parte', () => {
    expect(sharePercent(1, 3)).toBe(33);
    expect(sharePercent(2, 3)).toBe(67);
    expect(sharePercent(5, 0)).toBe(0);
    expect(sharePercent(10, 5)).toBe(100);
  });

  it('uso pequeno não vira "0%", que diria que não houve uso', () => {
    expect(shareLabel(1, 1000)).toBe('menos de 1%');
    expect(shareLabel(0, 1000)).toBe('0%');
    expect(shareLabel(1, 4)).toBe('25%');
  });
});
