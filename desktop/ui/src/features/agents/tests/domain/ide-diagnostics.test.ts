import { describe, expect, it } from 'vitest';

import { configuredChip, divergenceLabel } from '../../domain/ide-diagnostics';

describe('ide-diagnostics', () => {
  it('marca Parcial quando há limite conhecido na IDE configurada', () => {
    expect(
      configuredChip({
        configured: true,
        divergences: [{ code: 'no-prompt-hook', message: 'sem hook' }]
      })
    ).toEqual({ label: 'Parcial', tone: 'warning' });
    expect(
      configuredChip({
        configured: true,
        divergences: [{ code: 'agents-md-missing', message: 'falta AGENTS.md' }]
      })
    ).toEqual({ label: 'Parcial', tone: 'warning' });
  });

  it('mantém Configurada sem divergência parcial', () => {
    expect(configuredChip({ configured: true, divergences: [] })).toEqual({
      label: 'Configurada',
      tone: 'success'
    });
  });

  it('nomeia a falta do AGENTS.md', () => {
    expect(divergenceLabel('agents-md-missing')).toBe('Falta o AGENTS.md');
  });
});
