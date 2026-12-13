import { describe, expect, it } from 'vitest';

import { codeFromReason, omissionLabel, summarizeOmissionCodes } from './omission-codes';

describe('omission-codes', () => {
  it('rotula códigos estáveis e deixa desconhecido como veio', () => {
    expect(omissionLabel('budget')).toBe('orçamento');
    expect(omissionLabel('ide_closed')).toBe('fonte fechada à IDE');
    expect(omissionLabel('custom')).toBe('custom');
  });

  it('resume contagens por código', () => {
    expect(summarizeOmissionCodes([])).toBeNull();
    expect(
      summarizeOmissionCodes([
        { code: 'budget' },
        { code: 'ide_closed' },
        { code: 'budget' }
      ])
    ).toBe('orçamento (2), fonte fechada à IDE');
  });

  it('extrai código do motivo skipped no formato code: texto', () => {
    expect(codeFromReason('budget: Não coube no orçamento de tokens.')).toBe('budget');
    expect(codeFromReason('ide_closed: A política do vínculo fecha esta fonte para a IDE.')).toBe('ide_closed');
    expect(codeFromReason('sem focus: evidência lexical não pedida')).toBeNull();
    expect(codeFromReason(null)).toBeNull();
  });
});
