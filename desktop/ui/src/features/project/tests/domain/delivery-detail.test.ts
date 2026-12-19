import { describe, expect, it } from 'vitest';

import {
  itemsByClassification,
  limitItems,
  omissionGroups,
  originGroups,
  pieceRows
} from '../../domain/delivery-detail';
import { CURSOR, delivery, INTERNAL } from '../support/delivery-data';

describe('originGroups', () => {
  it('agrupa as fontes por assunto, com a contagem, na ordem em que vieram', () => {
    expect(originGroups(CURSOR.sources)).toEqual([
      { section: 'identity', label: 'identidade do projeto', count: 1 },
      { section: 'relations', label: 'como os arquivos se relacionam', count: 1 },
      { section: 'knowledge', label: 'conhecimento aprovado', count: 1 },
      { section: 'shared', label: 'conhecimento de outros projetos', count: 1 }
    ]);
    expect(originGroups([])).toEqual([]);
  });
});

describe('pieceRows', () => {
  it('diz o estado em texto, com os itens que a peça trouxe ou o motivo de ter ficado de fora', () => {
    const rows = pieceRows(CURSOR.selection);

    expect(rows.map((row) => [row.label, row.stateLabel, row.detail])).toEqual([
      ['Identidade', 'usou', '1 item(ns)'],
      ['Léxico', 'vazio', 'focus sem trechos no índice'],
      ['Brain', 'usou', '2 item(ns)'],
      ['Estrutural', 'usou', '1 item(ns), 1 de fora']
    ]);
    expect(rows[1]).toMatchObject({ plain: 'o vocabulário do projeto', state: 'empty' });
  });

  it('traduz o código do motivo e deixa um estado desconhecido como veio', () => {
    const [skipped] = pieceRows(INTERNAL.selection.filter((entry) => entry.piece === 'structural'));
    expect(skipped).toMatchObject({ state: 'skipped', stateLabel: 'pulou', detail: 'orçamento' });

    const [other] = pieceRows([{ piece: 'identity', state: 'novo', reason: null }]);
    expect(other).toMatchObject({ state: 'other', stateLabel: 'novo', detail: null });
  });
});

describe('itemsByClassification', () => {
  it('agrupa do declarado ao inferido e só mostra o que tem item', () => {
    const groups = itemsByClassification(CURSOR.sources);

    expect(groups.map((group) => [group.label, group.items.length])).toEqual([
      ['Declarado', 1],
      ['Aprovado por você', 1],
      ['Referência de outro projeto', 1],
      ['Descoberto', 1]
    ]);
  });

  it('uma classificação nova vai depois das conhecidas, com o nome que veio', () => {
    const odd = { ...CURSOR.sources[0]!, classification: 'misteriosa', ref: 'm-1' };
    const groups = itemsByClassification([odd, ...CURSOR.sources]);

    expect(groups[groups.length - 1]).toMatchObject({ code: 'misteriosa', label: 'misteriosa' });
  });
});

describe('limitItems', () => {
  const many = Array.from({ length: 12 }, (_, index) => ({ ...CURSOR.sources[0]!, ref: `item-${index}` }));
  const groups = itemsByClassification([...many, CURSOR.sources[2]!]);

  it('corta no teto contando por todos os grupos', () => {
    const limited = limitItems(groups, 10);

    expect(limited).toHaveLength(1);
    expect(limited[0]!.items).toHaveLength(10);
  });

  it('o teto pode cair no meio do segundo grupo; sem teto, mostra tudo', () => {
    expect(limitItems(groups, 12).map((group) => group.items.length)).toEqual([12]);
    expect(limitItems(groups, 13).map((group) => group.items.length)).toEqual([12, 1]);
    expect(limitItems(groups, null).map((group) => group.items.length)).toEqual([12, 1]);
  });
});

describe('omissionGroups', () => {
  it('agrupa por motivo, do mais frequente ao menos, com os itens', () => {
    const omittedItems = [
      { section: 'history', ref: 'run-9', code: 'budget', reason: 'budget' },
      { section: 'harness', ref: 'h-1', code: 'outside_role', reason: 'x' },
      { section: 'history', ref: 'run-8', code: 'budget', reason: 'budget' }
    ];

    expect(omissionGroups(delivery({ omittedItems, omitted: 3 }))).toEqual([
      { code: 'budget', headline: 'Passou do orçamento', count: 2, refs: ['run-9', 'run-8'] },
      { code: 'outside_role', headline: 'Fora do papel', count: 1, refs: ['h-1'] }
    ]);
  });

  it('registro antigo só diz quantos passaram do orçamento; sem nada de fora, não há grupo', () => {
    expect(omissionGroups(delivery({ omittedItems: [], omitted: 2 }))).toEqual([
      { code: 'budget', headline: 'Passou do orçamento', count: 2, refs: [] }
    ]);
    expect(omissionGroups(delivery({ omittedItems: [], omitted: 0 }))).toEqual([]);
  });
});
