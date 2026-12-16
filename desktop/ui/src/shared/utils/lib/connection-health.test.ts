import { describe, expect, it } from 'vitest';

import { healthTone } from './connection-health';

const health = (state: 'ok' | 'attention' | 'disconnected', reason: string | null = null) => ({
  state,
  reason,
  label: 'x',
  message: null,
  fix: null
});

describe('healthTone', () => {
  it('conectada é sucesso; sem credencial ou chave nunca testada é neutro', () => {
    expect(healthTone(health('ok'))).toBe('success');
    expect(healthTone(health('disconnected', 'not_connected'))).toBe('neutral');
    expect(healthTone(health('attention', 'untested'))).toBe('neutral');
  });

  it('o que passa sozinho avisa; o que pede ação da pessoa é perigo', () => {
    expect(healthTone(health('attention', 'rate_limited'))).toBe('warning');
    expect(healthTone(health('attention', 'provider_unavailable'))).toBe('warning');
    expect(healthTone(health('attention', 'timeout'))).toBe('warning');
    expect(healthTone(health('attention', 'credential_rejected'))).toBe('danger');
    expect(healthTone(health('attention', 'credential_expired'))).toBe('danger');
    expect(healthTone(health('attention', null))).toBe('danger');
  });
});
