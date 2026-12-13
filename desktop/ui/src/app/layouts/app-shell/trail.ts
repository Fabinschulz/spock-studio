import type { Crumb, PageTabSet } from '@/shared/components';
import { cyclePattern, executionPattern, paths } from '@/shared/routing';

import { AREAS, tabOwner, type NavArea } from './navigation';

const EXECUTION_PREFIX = executionPattern.split('/:')[0] ?? '';
const CYCLE_PREFIX = cyclePattern.split('/:')[0] ?? '';

const areaCrumb = (area: NavArea): Crumb => ({ label: area.label, to: area.to });

// A execução abre-se a partir de uma lista e não está no menu, então a trilha dela passa pela lista.
function executionTrail(): Crumb[] {
  const operations = AREAS.find((area) => area.id === 'operations');
  const runs = operations?.items.find((item) => item.to === paths.runs);
  return [
    ...(operations ? [areaCrumb(operations)] : []),
    { label: runs?.label ?? '', to: paths.runs },
    { label: 'Execução' }
  ];
}

// A tarefa do ciclo abre-se a partir da visão geral e não está no menu: a trilha dela passa pela visão geral.
function cycleTrail(): Crumb[] {
  const engineering = AREAS.find((area) => area.id === 'engineering');
  const overview = engineering?.items.find((item) => item.to === paths.cycle);
  return [
    ...(engineering ? [areaCrumb(engineering)] : []),
    { label: overview?.label ?? '', to: paths.cycle },
    { label: 'Tarefa' }
  ];
}

export function tabSetOf(pathname: string): PageTabSet | null {
  const owner = tabOwner(pathname);
  return owner?.item.tabs ? { label: owner.item.label, tabs: owner.item.tabs } : null;
}

export function trailOf(pathname: string): Crumb[] {
  if (pathname.startsWith(`${EXECUTION_PREFIX}/`)) return executionTrail();
  if (pathname.startsWith(`${CYCLE_PREFIX}/`)) return cycleTrail();

  const owner = tabOwner(pathname);
  if (owner) return [areaCrumb(owner.area), { label: owner.item.label, to: owner.item.to }, { label: owner.tab.label }];

  for (const area of AREAS) {
    const item = area.items.find((entry) => entry.to === pathname);
    if (item) return [areaCrumb(area), { label: item.label }];
  }
  return [];
}
