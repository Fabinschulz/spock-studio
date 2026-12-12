import fixture from '@contracts/fixtures/golden/integration-preflight.json';
import { describe, expect, it } from 'vitest';

import { preflightResultSchema } from './preflight';

// A fixture é o que o motor respondeu de verdade (provedores falsos), gerada por PreflightTests.
describe('contrato da pré-checagem (fixture do motor)', () => {
  const { preflight } = preflightResultSchema.parse(fixture);

  it('traz os estados e diz o que bloqueia', () => {
    const statuses = new Set(preflight.capabilities.map((item) => item.status));
    expect(statuses).toEqual(new Set(['ok', 'missing', 'not_verified']));
    expect(preflight.canProceed).toBe(false);
    expect(preflight.blocking.length).toBeGreaterThan(0);
    for (const id of preflight.blocking) {
      const item = preflight.capabilities.find((capability) => capability.id === id);
      expect(item).toMatchObject({ status: 'missing', required: true });
    }
  });

  it('toda falta e todo não verificado trazem o motivo e o conserto; o que está certo, não', () => {
    for (const item of preflight.capabilities) {
      if (item.status === 'ok') expect(item.reason).toBeNull();
      else expect(item.reason?.message.length).toBeGreaterThan(0);
      if (item.status === 'missing') expect(item.fix?.length).toBeGreaterThan(0);
    }
  });

  it('não carrega credencial nem endereço', () => {
    const text = JSON.stringify(fixture);
    expect(text).not.toMatch(/token-de-teste|Bearer|Basic |https?:\/\//);
  });
});
