import { describe, expect, it } from 'vitest';

import type { Discovery } from '@/shared/schema';

import { specificationRead } from '../../domain/specification-read';

const NOT_INSTALLED: Discovery['specification'] = {
  state: 'not_installed',
  version: null,
  lockedHash: null,
  computedHash: null,
  versionTested: false,
  problems: []
};
const spec = (over: Partial<Discovery['specification']> = {}) => specificationRead({ ...NOT_INSTALLED, ...over });

describe('leitura da especificação', () => {
  it('cada estado tem rótulo e tom', () => {
    expect(spec({ state: 'not_installed' })).toMatchObject({ label: 'Ainda não instalada', tone: 'neutral' });
    expect(spec({ state: 'installed' })).toMatchObject({ label: 'Instalada e conferida', tone: 'success' });
    expect(spec({ state: 'drifted' })).toMatchObject({ label: 'Diferente da aplicada', tone: 'warning' });
    expect(spec({ state: 'invalid' })).toMatchObject({ label: 'Inválida', tone: 'danger' });
  });

  it('mostra a versão e se foi testada, e os dois hashes encurtados', () => {
    const read = spec({
      state: 'drifted',
      version: '1.2.0',
      versionTested: true,
      lockedHash: 'abcdef0123456789abcdef',
      computedHash: '0123456789abcdef012345'
    });
    expect(read.facts).toEqual(['Versão 1.2.0, testada com o Spock', 'Registrada abcdef012345, atual 0123456789ab']);
  });

  it('sem versão nem hash, não há o que listar', () => {
    expect(spec({ state: 'not_installed' }).facts).toEqual([]);
  });

  it('leva os problemas que o motor listou', () => {
    expect(spec({ state: 'invalid', problems: ['falta o campo x'] }).problems).toEqual(['falta o campo x']);
  });
});
