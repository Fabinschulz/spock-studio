import { USAGE_PROFILE_IDS, type UsageProfileId } from '@/shared/usage-profile';

import { WORK_AREAS } from './areas';
import { SETTINGS } from './areas/settings';
import type { NavArea } from './types';

/** Sem lista de perfis, todos veem; com ela, basta um perfil escolhido estar nela. */
export function visibleTo(
  entry: { profiles?: readonly UsageProfileId[] },
  profiles: readonly UsageProfileId[]
): boolean {
  return !entry.profiles || entry.profiles.some((id) => profiles.includes(id));
}

export interface Navigation {
  /** As áreas de trabalho que o menu mostra, já com as telas filtradas. */
  work: readonly NavArea[];
  settings: NavArea;
  /** A área como o menu a mostra; uma área fora dos perfis (aberta por um link da conversa) aparece inteira. */
  shown: (area: NavArea) => NavArea;
}

/**
 * O menu de quem escolheu estes perfis: a união do que cada um vê. Cada área e cada tela existe uma vez só nas definições
 * em `areas/`, então perfis que se sobrepõem não repetem nada. A Home e as Configurações são de todos. Sem escolha (o
 * portão da primeira abertura impede isso na janela), nada é escondido.
 */
export function navigationFor(chosen: readonly UsageProfileId[]): Navigation {
  const profiles = chosen.length > 0 ? chosen : USAGE_PROFILE_IDS;
  const filtered = (area: NavArea): NavArea => {
    const items = area.items.filter((item) => visibleTo(item, profiles));
    // A área abre numa tela que o perfil vê: se a de partida saiu do menu dele, vale a primeira que ficou.
    const opensOnShown = items.length === 0 || items.some((item) => item.to === area.to);
    return { ...area, items, to: opensOnShown ? area.to : (items.find((item) => item.to)?.to ?? area.to) };
  };
  const work = WORK_AREAS.filter((area) => visibleTo(area, profiles))
    .map(filtered)
    .filter((area) => area.id === 'home' || area.items.length > 0);
  return {
    work,
    settings: filtered(SETTINGS),
    shown: (area) => (area.id === 'settings' ? filtered(area) : (work.find((item) => item.id === area.id) ?? area))
  };
}
