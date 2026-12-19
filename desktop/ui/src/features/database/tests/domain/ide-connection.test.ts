import { describe, expect, it } from 'vitest';

import type { DatabaseIde, DatabaseView } from '@/shared/schema';

import { ideDatabaseRows, ideFileRows, ideName, needsHarnessPlan } from '../../domain/ide-connection';

const ide = (overrides: Partial<DatabaseIde> = {}): DatabaseIde => ({
  configPath: '.spock/dbhub.toml',
  config: 'inSync',
  entries: [{ environment: 'claude-code', path: '.mcp.json', state: 'inSync' }],
  ...overrides
});

const view = (overrides: Partial<DatabaseView> = {}): DatabaseView => ({
  id: 'loja',
  engine: 'postgres',
  ssl: false,
  path: null,
  maxRows: null,
  declared: true,
  local: null,
  passwordStored: false,
  configured: true,
  savedHere: true,
  fileExists: null,
  ...overrides
});

describe('ideFileRows', () => {
  it('põe o arquivo do DBHub primeiro e uma linha por IDE, com o nome legível', () => {
    const rows = ideFileRows(
      ide({
        entries: [
          { environment: 'claude-code', path: '.mcp.json', state: 'inSync' },
          { environment: 'codex', path: '.codex/config.toml', state: 'inSync' }
        ]
      })
    );

    expect(rows.map((row) => row.title)).toEqual([
      'Configuração do DBHub',
      'Claude Code · chave spock-db',
      'Codex · chave spock-db'
    ]);
    expect(rows.every((row) => row.tone === 'success' && row.hint === null)).toBe(true);
  });

  it.each([
    ['absent', 'Ainda não gravado', 'ainda não gravou'],
    ['differs', 'Diferente do esperado', 'Planeje de novo'],
    ['unreadable', 'Não deu para ler', 'não pôde ser lido']
  ] as const)('diz o que o estado %s significa para o arquivo do DBHub', (state, label, hint) => {
    const [config] = ideFileRows(ide({ config: state }));

    expect(config).toMatchObject({ state, label, tone: 'warning' });
    expect(config?.hint).toContain(hint);
  });

  it('cita o arquivo da IDE na dica da chave', () => {
    const [, key] = ideFileRows(
      ide({ entries: [{ environment: 'cursor', path: '.cursor/mcp.json', state: 'differs' }] })
    );

    expect(key?.hint).toContain('.cursor/mcp.json');
  });
});

describe('needsHarnessPlan', () => {
  it('é falso só com o arquivo e todas as chaves em dia', () => {
    expect(needsHarnessPlan(ide())).toBe(false);
  });

  it.each([
    ['o arquivo diverge', ide({ config: 'differs' })],
    ['uma chave falta', ide({ entries: [{ environment: 'claude-code', path: '.mcp.json', state: 'absent' }] })],
    ['nenhuma IDE recebeu a chave', ide({ entries: [] })]
  ])('é verdadeiro quando %s', (_, value) => {
    expect(needsHarnessPlan(value)).toBe(true);
  });
});

describe('ideDatabaseRows', () => {
  it('lista só os declarados e diz o motivo de quem fica de fora', () => {
    const rows = ideDatabaseRows([
      view(),
      view({ id: 'rascunho', declared: false, configured: false }),
      view({ id: 'novo', configured: false, passwordStored: false })
    ]);

    expect(rows.map((row) => [row.id, row.reaches])).toEqual([
      ['loja', true],
      ['novo', false]
    ]);
    expect(rows[0]?.reason).toBeNull();
    expect(rows[1]?.reason).toBe('Salve a conexão e a senha neste computador.');
  });
});

describe('ideName', () => {
  it('conhece as três IDEs e devolve o id das outras', () => {
    expect([ideName('claude-code'), ideName('cursor'), ideName('codex'), ideName('zed')]).toEqual([
      'Claude Code',
      'Cursor',
      'Codex',
      'zed'
    ]);
  });
});
