import { describe, expect, it } from 'vitest';

import { paths } from '@/shared/routing';

import { AREAS, describeConnectionAttention, itemHolds, tabOwner, visibleTo } from '.';

describe('visibleTo · quem vê uma tela ou área', () => {
  it('sem lista de perfis, todos veem', () => {
    expect(visibleTo({}, ['management'])).toBe(true);
  });

  it('com a lista, basta um dos perfis escolhidos estar nela', () => {
    const entry = { profiles: ['engineering', 'quality'] as const };

    expect(visibleTo(entry, ['management', 'quality'])).toBe(true);
    expect(visibleTo(entry, ['management'])).toBe(false);
  });
});

describe('describeConnectionAttention', () => {
  it('sem conexão para corrigir, não há aviso', () => {
    expect(describeConnectionAttention(0)).toBeUndefined();
  });

  it('com conexões para corrigir, mostra o número em tom de atenção', () => {
    expect(describeConnectionAttention(3)).toMatchObject({ text: '3', tone: 'warning' });
  });
});

describe('itemHolds · o item é a tela aberta ou uma das suas abas', () => {
  const history = AREAS.flatMap((area) => area.items).find((item) => item.id === 'history')!;

  it('vale para o destino do item e para as abas que ele divide', () => {
    expect(itemHolds(history, paths.timeline)).toBe(true);
    expect(itemHolds(history, paths.audit)).toBe(true);
  });

  it('não vale para uma tela de outro item', () => {
    expect(itemHolds(history, paths.portfolio)).toBe(false);
  });
});

describe('tabOwner · a aba da tela aberta', () => {
  it('devolve a área, o item e a aba de uma tela que divide item', () => {
    const owner = tabOwner(paths.audit);

    expect(owner).toMatchObject({ area: { id: 'projects' }, item: { id: 'history' }, tab: { id: 'audit' } });
  });

  it('devolve null numa tela que não divide item', () => {
    expect(tabOwner(paths.portfolio)).toBeNull();
  });
});
