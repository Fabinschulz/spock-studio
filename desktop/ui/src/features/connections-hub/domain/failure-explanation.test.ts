import { describe, expect, it } from 'vitest';

import { explainFailure, formatEntryReport } from './failure-explanation';
import type { HubEntry } from './hub-entry';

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
  projects: 0,
  manageTo: '/cloud',
  recheck: { kind: 'cloud', id: 'c1' },
  ...overrides
});

describe('hub · explicação da falha', () => {
  it('um código conhecido diz o que houve e o que fazer', () => {
    expect(explainFailure('MODEL_AUTH_FAILED', 'recusou')).toEqual({
      happened: 'O provedor recusou a chave de API.',
      todo: expect.stringContaining('crie outra no site do provedor')
    });
  });

  it('na nuvem, o que fazer é a mensagem do motor, que já traz o comando do provedor', () => {
    const explanation = explainFailure('CLOUD_CREDENTIALS_EXPIRED', 'Rode aws sso login e valide de novo.');

    expect(explanation.happened).toBe('As credenciais da nuvem expiraram.');
    expect(explanation.todo).toBe('Rode aws sso login e valide de novo.');
  });

  it('um código desconhecido mostra a mensagem do próprio motor, sem inventar causa', () => {
    expect(explainFailure('CODIGO_NOVO', 'Algo que só o motor sabe.')).toEqual({
      happened: 'Algo que só o motor sabe.',
      todo: expect.stringContaining('copie o relatório')
    });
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
