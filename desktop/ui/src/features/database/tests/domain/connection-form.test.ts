import { describe, expect, it } from 'vitest';

import {
  EMPTY_FORM,
  describeTarget,
  formFrom,
  formatDatabasesMeta,
  parseNumber,
  slugifyId,
  splitHostPort,
  toInput,
  validateForm,
  type ConnectionForm
} from '../../domain/connection-form';

const network: ConnectionForm = {
  ...EMPTY_FORM,
  id: 'loja',
  host: 'db.interno',
  database: 'loja_prod',
  user: 'leitor',
  password: 'x'
};

describe('parseNumber', () => {
  it('vazio é "usar o padrão"; fora do intervalo ou fracionado é erro', () => {
    expect(parseNumber('  ', 1, 10)).toBeNull();
    expect(parseNumber('5', 1, 10)).toBe(5);
    expect(parseNumber('0', 1, 10)).toBe('invalid');
    expect(parseNumber('11', 1, 10)).toBe('invalid');
    expect(parseNumber('2,5', 1, 10)).toBe('invalid');
  });
});

describe('validateForm', () => {
  it('um banco de rede completo não tem erro', () => {
    expect(validateForm(network, false)).toEqual({});
  });

  it('um banco de rede vazio pede o que falta, campo a campo, sem pedir arquivo', () => {
    const errors = validateForm(EMPTY_FORM, false);
    expect(Object.keys(errors).sort()).toEqual(['database', 'host', 'id', 'password', 'user']);
  });

  it('o nome segue a regra do motor: começa por letra, minúsculas, números e hífen', () => {
    for (const id of ['Loja', '1loja', 'a', 'loja_prod', 'loja prod', 'a'.repeat(32)]) {
      expect(validateForm({ ...network, id }, false).id, id).toBeTruthy();
    }
    for (const id of ['loja', 'ab', 'loja-prod-2', `a${'b'.repeat(30)}`]) {
      expect(validateForm({ ...network, id }, false).id, id).toBeUndefined();
    }
  });

  it('ao editar o nome não é conferido, e a senha precisa ser digitada de novo', () => {
    const errors = validateForm({ ...network, id: 'Qualquer Coisa', password: '' }, true);
    expect(errors.id).toBeUndefined();
    expect(errors.password).toMatch(/de novo/);
  });

  it('o endereço aceita nome, IP e IPv6 entre colchetes, mas não porta nem barra', () => {
    for (const host of ['localhost', 'db.interno', '10.0.0.5', '[::1]']) {
      expect(validateForm({ ...network, host }, false).host, host).toBeUndefined();
    }
    for (const host of ['db:5432', 'db/x', ' ', '-db']) {
      expect(validateForm({ ...network, host }, false).host, host).toBeTruthy();
    }
  });

  it('a porta e o limite de linhas fora do intervalo são recusados', () => {
    expect(validateForm({ ...network, port: '70000' }, false).port).toMatch(/1 a 65535/);
    expect(validateForm({ ...network, maxRows: '2000' }, false).maxRows).toMatch(/1 a 1000/);
    expect(validateForm({ ...network, port: '5433', maxRows: '200' }, false)).toEqual({});
  });

  it('o SQLite pede só o arquivo, com a extensão certa, e ignora o que é de rede', () => {
    const sqlite = { ...EMPTY_FORM, id: 'local', engine: 'sqlite' };
    expect(Object.keys(validateForm(sqlite, false))).toEqual(['path']);
    expect(validateForm({ ...sqlite, path: 'db/dev.txt' }, false).path).toMatch(/\.db, \.sqlite/);
    expect(validateForm({ ...sqlite, path: 'db/dev.sqlite' }, false)).toEqual({});
    expect(validateForm({ ...sqlite, path: 'db/dev.sqlite3', port: '99999' }, false)).toEqual({});
  });
});

describe('toInput', () => {
  it('apara os textos, converte os números e leva a senha como foi digitada', () => {
    expect(
      toInput({ ...network, id: ' loja ', host: ' db.interno ', port: '5433', maxRows: '100', password: ' s ' })
    ).toMatchObject({
      id: 'loja',
      host: 'db.interno',
      port: 5433,
      maxRows: 100,
      password: ' s '
    });
  });

  it('no SQLite a porta nunca vai', () => {
    expect(toInput({ ...EMPTY_FORM, engine: 'sqlite', path: ' db/x.db ', port: '5432' })).toMatchObject({
      port: null,
      path: 'db/x.db'
    });
  });
});

describe('formFrom e describeTarget', () => {
  const view = {
    id: 'loja',
    engine: 'postgres',
    ssl: true,
    path: null,
    maxRows: 200,
    declared: true,
    local: { host: 'db', port: 5433, database: 'loja', user: 'leitor', savedAt: '2026-12-01T10:00:00Z' },
    passwordStored: true,
    configured: true,
    savedHere: true,
    fileExists: null
  };

  it('o formulário de edição nunca traz a senha', () => {
    expect(formFrom(view)).toMatchObject({
      id: 'loja',
      host: 'db',
      port: '5433',
      password: '',
      maxRows: '200',
      ssl: true
    });
  });

  it('descreve o destino como usuário@servidor:porta/banco ou como o arquivo', () => {
    expect(describeTarget(view)).toBe('leitor@db:5433/loja');
    expect(describeTarget({ ...view, local: null, path: 'db/dev.sqlite' })).toBe('db/dev.sqlite');
    expect(describeTarget({ ...view, local: null, path: null })).toBeNull();
  });
});

describe('formatDatabasesMeta', () => {
  it('conta no singular e no plural', () => {
    expect(formatDatabasesMeta(0)).toBe('Nenhum banco');
    expect(formatDatabasesMeta(1)).toBe('1 banco');
    expect(formatDatabasesMeta(3)).toBe('3 bancos');
  });
});

describe('slugifyId', () => {
  it.each([
    ['Loja Matriz', 'loja-matriz'],
    ['relatórios_2024', 'relatorios-2024'],
    ['  Café ', 'cafe-'],
    ['9lojas', 'lojas'],
    ['--a$b', 'ab']
  ])('%s vira %s', (typed, expected) => {
    expect(slugifyId(typed)).toBe(expected);
  });

  it('corta no limite de 31 caracteres que o motor aceita', () => {
    expect(slugifyId('a'.repeat(50))).toHaveLength(31);
  });

  it('o que sai sempre passa na regra do motor, quando sobra algo', () => {
    expect(validateForm({ ...network, id: slugifyId('Minha Loja Nº 3') }, false).id).toBeUndefined();
  });
});

describe('splitHostPort', () => {
  it('separa servidor e porta colados', () => {
    expect(splitHostPort('db.interno:1433')).toEqual({ host: 'db.interno', port: '1433' });
  });

  it('deixa quieto o que não é servidor:porta', () => {
    expect(splitHostPort('db.interno')).toBeNull();
    expect(splitHostPort('[::1]:5432')).toBeNull();
    expect(splitHostPort('db:porta')).toBeNull();
  });
});
