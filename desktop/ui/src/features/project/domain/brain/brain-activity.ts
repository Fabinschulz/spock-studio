import type { KnowledgeSeries } from '@/shared/schema';

import type { BrainIndex } from './brain-graph';
import { nodeIds } from './brain-model';
import { monthLabel, type Period } from './brain-series';

/**
 * "Com commit no período": quais módulos do mapa tiveram commit entre dois meses. Não filtra nem altera o grafo: devolve só o que
 * o desenho deve esmaecer. O módulo esmaecido continua no mapa, com todas as relações, e continua podendo ser escolhido.
 */
export interface ActivityScope {
  /** Os ids dos nós a esmaecer: módulos sem commit no período e os arquivos deles. */
  faded: ReadonlySet<string>;
  /** Módulos do mapa que tiveram commit no período (ou que a série não deixa afirmar que não tiveram). */
  passing: number;
  /** Módulos do mapa. */
  total: number;
  /** Módulos que a série cortou: não se sabe se tiveram commit, então não são esmaecidos. */
  unknown: number;
}

const inPeriod = (month: string, period: Period) =>
  (period.from === null || month >= period.from) && (period.to === null || month <= period.to);

/**
 * Nulo quando a série não foi lida (sem índice, inteligência desligada ou sem commits com data): sem dado, não há o que esmaecer, e
 * a tela diz isso em vez de apagar o mapa. O motor traz só os módulos de mais commits (`modulesCut`): com corte, o módulo que a série
 * não lista pode ter commit, então ele fica como está e entra em `unknown`.
 */
export function activityScope(index: BrainIndex, series: KnowledgeSeries | null, period: Period): ActivityScope | null {
  if (series === null || series.state !== 'read' || series.commits === 0) return null;
  const active = new Set<string>();
  for (const module of series.modules) {
    if (module.months.some((item) => item.commits > 0 && inPeriod(item.month, period))) active.add(module.id);
  }
  const listed = new Set(series.modules.map((module) => module.id));
  const faded = new Set<string>();
  let passing = 0;
  let total = 0;
  let unknown = 0;
  for (const node of index.graph.nodes) {
    if (node.category !== 'module') continue;
    total += 1;
    const id = node.id.slice(nodeIds.module('').length);
    if (active.has(id)) {
      passing += 1;
    } else if (series.modulesCut > 0 && !listed.has(id)) {
      passing += 1;
      unknown += 1;
    } else {
      faded.add(node.id);
      for (const child of index.children.get(node.id) ?? []) faded.add(child.id);
    }
  }
  return { faded, passing, total, unknown };
}

/** O período dito por extenso, para o chip do filtro e o contador. */
export function periodText(period: Period): string {
  if (period.from !== null && period.to !== null) {
    return period.from === period.to
      ? `em ${monthLabel(period.from)}`
      : `de ${monthLabel(period.from)} a ${monthLabel(period.to)}`;
  }
  if (period.from !== null) return `desde ${monthLabel(period.from)}`;
  if (period.to !== null) return `até ${monthLabel(period.to)}`;
  return 'em todo o histórico do índice';
}
