import { describe, expect, it } from 'vitest';

import { explainEntry, formatEntryReport } from '../../domain/failure-explanation';
import type { HubEntry } from '../../domain/hub-entry';

const NOW = new Date('2026-11-16T12:00:00Z');

const entry = (overrides: Partial<HubEntry> = {}): HubEntry => ({
  id: 'cloud:c1',
  kind: 'cloud',
  provider: 'aws',
  name: 'AWS padrão',
  detail: 'Amazon Web Services',
  health: 'attention',
  statusLabel: 'Credenciais expiradas',
  tone: 'warning',
  checkedAt: '2026-11-15T04:46:12Z',
  failure: {
    code: 'CLOUD_CREDENTIALS_EXPIRED',
    message: 'Rode aws sso login e valide de novo.',
    at: '2026-11-15T04:40:09Z'
  },
  explanation: { happened: 'As credenciais da nuvem expiraram.', todo: 'Rode aws sso login e valide de novo.' },
  projects: 0,
  manageTo: '/cloud',
  recheck: { kind: 'cloud', id: 'c1' },
  ...overrides
});

describe('hub · explicação da falha', () => {
  it('a explicação é a do motor, para serviços, nuvem e modelos', () => {
    expect(explainEntry(entry())).toEqual({
      happened: 'As credenciais da nuvem expiraram.',
      todo: 'Rode aws sso login e valide de novo.'
    });
  });

  it('um erro que chegou sem explicação mostra a mensagem do próprio motor, sem inventar causa', () => {
    const bare = entry({
      explanation: null,
      failure: { code: 'CODIGO_NOVO', message: 'Algo que só o motor sabe.', at: '2026-11-15T04:40:09Z' }
    });

    expect(explainEntry(bare)).toEqual({
      happened: 'Algo que só o motor sabe.',
      todo: expect.stringContaining('copie o relatório')
    });
  });

  it('sem erro e sem explicação, não há o que explicar', () => {
    expect(explainEntry(entry({ explanation: null, failure: null }))).toBeNull();
  });
});

describe('hub · relatório para o suporte', () => {
  it('traz nome, tipo, estado, a explicação e o erro do motor', () => {
    const report = formatEntryReport(entry(), NOW);

    expect(report).toContain('Conexão: AWS padrão');
    expect(report).toContain('Tipo: Nuvem');
    expect(report).toContain('Estado: Credenciais expiradas');
    expect(report).toContain('Última conferência: há 1 dia');
    expect(report).toContain('O que aconteceu: As credenciais da nuvem expiraram.');
    expect(report).toContain('Código do erro: CLOUD_CREDENTIALS_EXPIRED');
    expect(report).toContain('Mensagem do motor: Rode aws sso login e valide de novo.');
  });

  it('sem erro, o relatório é só o estado, e sem conferência diz "nunca"', () => {
    const report = formatEntryReport(entry({ failure: null, checkedAt: null }), NOW);

    expect(report).toContain('Última conferência: nunca');
    expect(report).not.toContain('Código do erro');
  });
});
