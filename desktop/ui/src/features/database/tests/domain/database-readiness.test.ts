import { describe, expect, it } from 'vitest';

import type { DatabaseView } from '@/shared/schema';

import { notReady } from '../../domain/database-readiness';

const sqlite: DatabaseView = {
  id: 'loja',
  engine: 'sqlite',
  ssl: false,
  path: 'db/loja.sqlite',
  maxRows: null,
  declared: false,
  local: null,
  passwordStored: false,
  configured: false,
  savedHere: true,
  fileExists: true
};

describe('notReady', () => {
  it('um banco pronto não tem pendência', () => {
    expect(notReady({ ...sqlite, declared: true, configured: true })).toBeNull();
  });

  it('SQLite sem o arquivo manda criar o arquivo, e o painel de configuração resolve', () => {
    const pending = notReady({ ...sqlite, fileExists: false });
    expect(pending?.reason).toMatch(/arquivo do SQLite não existe/);
    expect(pending?.fixableHere).toBe(true);
  });

  it('SQLite com o arquivo mas sem declaração diz que falta declarar, e não manda criar o arquivo', () => {
    const pending = notReady(sqlite);
    expect(pending?.reason).toMatch(/declarado no spock\.yaml/);
    expect(pending?.reason).not.toMatch(/crie/);
    expect(pending?.fixableHere).toBe(false);
  });

  it('banco de rede sem a senha manda salvar a conexão e a senha', () => {
    const pending = notReady({ ...sqlite, engine: 'postgres', path: null, fileExists: null });
    expect(pending?.reason).toMatch(/senha/);
    expect(pending?.fixableHere).toBe(true);
  });
});
