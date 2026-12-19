import { beforeEach, describe, expect, it } from 'vitest';

import { readSavedQueries, removeQuery, saveQuery, writeSavedQueries } from '../../domain/saved-queries';

beforeEach(() => window.localStorage.clear());

describe('consultas salvas', () => {
  it('a mesma consulta com o mesmo nome é substituída e a nova vai ao topo', () => {
    let saved = saveQuery([], 'Pedidos abertos', 'SELECT 1');
    saved = saveQuery(saved, 'Clientes', 'SELECT 2');
    saved = saveQuery(saved, 'Pedidos abertos', 'SELECT 3');

    expect(saved).toEqual([
      { name: 'Pedidos abertos', sql: 'SELECT 3' },
      { name: 'Clientes', sql: 'SELECT 2' }
    ]);
  });

  it('sem nome ou sem SQL nada é salvo', () => {
    expect(saveQuery([], '  ', 'SELECT 1')).toEqual([]);
    expect(saveQuery([], 'x', '  ')).toEqual([]);
  });

  it('remove pelo nome', () => {
    expect(
      removeQuery(
        [
          { name: 'a', sql: '1' },
          { name: 'b', sql: '2' }
        ],
        'a'
      )
    ).toEqual([{ name: 'b', sql: '2' }]);
  });

  it('cada projeto guarda as suas, e dado estragado vira lista vazia', () => {
    writeSavedQueries('p1', [{ name: 'a', sql: 'SELECT 1' }]);

    expect(readSavedQueries('p1')).toEqual([{ name: 'a', sql: 'SELECT 1' }]);
    expect(readSavedQueries('p2')).toEqual([]);
    window.localStorage.setItem('spock.savedQueries.p3', '{sem json');
    expect(readSavedQueries('p3')).toEqual([]);
    window.localStorage.setItem('spock.savedQueries.p4', JSON.stringify([{ name: 1 }, 'x']));
    expect(readSavedQueries('p4')).toEqual([]);
  });
});
