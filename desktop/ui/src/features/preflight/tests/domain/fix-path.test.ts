import { describe, expect, it } from 'vitest';

import { PREFLIGHT_FIX_PATH } from '../../domain/fix-path';
import { targetAction } from '../../domain/labels';

describe('PREFLIGHT_FIX_PATH', () => {
  it('"Abrir Serviços" leva à tela de Serviços, não à visão geral de Conexões', () => {
    expect(targetAction('connections')).toBe('Abrir Serviços');
    expect(PREFLIGHT_FIX_PATH.connections).toBe('/integracoes');
  });

  it('cada alvo tem a sua rota', () => {
    expect(PREFLIGHT_FIX_PATH).toEqual({
      connections: '/integracoes',
      agents: expect.stringMatching(/^\//),
      models: '/conexoes/modelos',
      harness: expect.stringMatching(/^\//)
    });
  });
});
