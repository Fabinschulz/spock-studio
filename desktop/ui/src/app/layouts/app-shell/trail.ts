import type { Crumb, PageTabSet } from '@/shared/components';
import { cyclePattern, executionPattern, paths } from '@/shared/routing';

import { areaOf, AREAS, tabOwner, type NavArea } from './navigation';

const EXECUTION_PREFIX = executionPattern.split('/:')[0] ?? '';
const CYCLE_PREFIX = cyclePattern.split('/:')[0] ?? '';

/** A área como o menu de quem usa a mostra: o elo dela leva à tela em que a área abre para esse perfil. */
type ShownArea = (area: NavArea) => NavArea;

const areaCrumb = (area: NavArea, shown: ShownArea): Crumb => ({ label: area.label, to: shown(area).to });

// A execução e a tarefa do ciclo abrem-se a partir de uma lista e não estão no menu: a trilha passa pela lista, na área
// em que ela estiver.
function trailThroughList(listPath: string, leaf: string, shown: ShownArea): Crumb[] {
  for (const area of AREAS) {
    const list = area.items.find((item) => item.to === listPath);
    if (list) return [areaCrumb(area, shown), { label: list.label, to: listPath }, { label: leaf }];
  }
  return [{ label: leaf }];
}

// O pedido saiu da lista do menu (a Home o prepara e inicia na conversa), mas a tela continua: a trilha diz a área dela.
function requestTrail(shown: ShownArea): Crumb[] {
  const area = areaOf(paths.engineeringRequest);
  return [...(area ? [areaCrumb(area, shown)] : []), { label: 'Pedidos' }];
}

export function tabSetOf(pathname: string): PageTabSet | null {
  const owner = tabOwner(pathname);
  return owner?.item.tabs ? { label: owner.item.label, tabs: owner.item.tabs } : null;
}

export function trailOf(pathname: string, shown: ShownArea = (area) => area): Crumb[] {
  if (pathname.startsWith(`${EXECUTION_PREFIX}/`)) return trailThroughList(paths.runs, 'Execução', shown);
  if (pathname.startsWith(`${CYCLE_PREFIX}/`)) return trailThroughList(paths.cycle, 'Tarefa', shown);
  if (pathname === paths.engineeringRequest) return requestTrail(shown);

  const owner = tabOwner(pathname);
  if (owner)
    return [areaCrumb(owner.area, shown), { label: owner.item.label, to: owner.item.to }, { label: owner.tab.label }];

  for (const area of AREAS) {
    const item = area.items.find((entry) => entry.to === pathname);
    if (item) return [areaCrumb(area, shown), { label: item.label }];
  }
  return [];
}
