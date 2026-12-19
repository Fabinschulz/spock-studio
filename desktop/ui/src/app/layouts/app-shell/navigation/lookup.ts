import { isWithin } from '@/shared/routing';

import { AREAS } from './areas';
import { HOME } from './areas/home';
import type { NavArea, NavItem, NavTab } from './types';

const prefixesOfItem = (item: NavItem): string[] =>
  [item.to, ...(item.tabs ?? []).map((tab) => tab.to)].filter((prefix): prefix is string => Boolean(prefix));

function prefixesOf(area: NavArea): string[] {
  return [...area.items.flatMap(prefixesOfItem), ...(area.alsoOwns ?? [])];
}

/** O item é a tela aberta, ou uma das abas que ele divide. */
export const itemHolds = (item: NavItem, pathname: string): boolean =>
  prefixesOfItem(item).some((prefix) => isWithin(pathname, prefix));

/** A área que contém a tela aberta, pelo prefixo mais específico; `null` numa rota que nenhuma área conhece. */
export function areaOf(pathname: string): NavArea | null {
  if (pathname === HOME.to) return HOME;
  let best: { area: NavArea; length: number } | null = null;
  for (const area of AREAS) {
    for (const prefix of prefixesOf(area)) {
      if (isWithin(pathname, prefix) && (best === null || prefix.length > best.length))
        best = { area, length: prefix.length };
    }
  }
  return best?.area ?? null;
}

/**
 * Como a tela aberta ocupa a área de trabalho; uma rota fora do menu é sempre página. Vale o item de prefixo mais
 * específico: o resumo do projeto está em `/projeto` e não pode falar pela tela de banco, que está sob ele.
 */
export function layoutOf(pathname: string): 'page' | 'workspace' {
  // A Home é a conversa: ocupa a área inteira, com o histórico rolando por dentro e o campo fixo embaixo.
  if (pathname === HOME.to) return 'workspace';
  let best: { layout: NavItem['layout']; length: number } | null = null;
  for (const area of AREAS) {
    for (const item of area.items) {
      const owners: { prefix: string | undefined; layout: NavItem['layout'] }[] = [
        { prefix: item.to, layout: item.layout },
        ...(item.tabs ?? []).map((tab) => ({ prefix: tab.to, layout: tab.layout ?? item.layout }))
      ];
      for (const { prefix, layout } of owners) {
        if (prefix && isWithin(pathname, prefix) && (best === null || prefix.length > best.length)) {
          best = { layout, length: prefix.length };
        }
      }
    }
  }
  return best?.layout ?? 'page';
}

/** A aba da tela aberta, com a área e o item que a contêm; `null` quando a tela não divide item com outras. */
export function tabOwner(pathname: string): { area: NavArea; item: NavItem; tab: NavTab } | null {
  for (const area of AREAS) {
    for (const item of area.items) {
      const tab = item.tabs?.find((entry) => entry.to === pathname);
      if (tab) return { area, item, tab };
    }
  }
  return null;
}
