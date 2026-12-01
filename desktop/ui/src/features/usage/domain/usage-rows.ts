import type { ModelUsage, ProjectUsage } from '@/shared/schema';

import { formatCount, shareLabel, sharePercent, totalTokens } from './usage-format';
import { modelName, modelProvider, purposesLabel } from './usage-labels';

interface Share {
  percent: number;
  shareLabel: string;
}

export interface ModelRow extends Share {
  key: string;
  name: string;
  provider: string | null;
  purposes: string;
  calls: number;
  inputTokens: number;
  outputTokens: number;
}

export interface ProjectRow extends Share {
  key: string;
  name: string;
  runs: number;
  calls: number;
  inputTokens: number;
  outputTokens: number;
  /** Os modelos do projeto, do que mais gastou ao que menos, para a linha dizer o que está por trás do número. */
  models: string;
}

/** Do que mais gastou ao que menos. Empate fica na ordem em que o motor mandou (a ordenação é estável). */
export function sortByTokens<T extends { inputTokens: number; outputTokens: number }>(items: readonly T[]): T[] {
  return [...items].sort((a, b) => totalTokens(b) - totalTokens(a));
}

const sumTokens = (items: readonly { inputTokens: number; outputTokens: number }[]): number =>
  items.reduce((sum, item) => sum + totalTokens(item), 0);

export function modelRows(byModel: readonly ModelUsage[]): ModelRow[] {
  const whole = sumTokens(byModel);
  return sortByTokens(byModel).map((usage) => ({
    key: `${usage.provider ?? ''}/${usage.model ?? ''}`,
    name: modelName(usage),
    provider: modelProvider(usage),
    purposes: purposesLabel(usage.purposes),
    calls: usage.calls,
    inputTokens: usage.inputTokens,
    outputTokens: usage.outputTokens,
    percent: sharePercent(totalTokens(usage), whole),
    shareLabel: shareLabel(totalTokens(usage), whole)
  }));
}

const modelsOf = (byModel: readonly ModelUsage[]): string =>
  sortByTokens(byModel)
    .map((usage) => `${modelName(usage)}: ${formatCount(totalTokens(usage))} tokens`)
    .join(' · ');

/** A parte de cada projeto é sobre a soma dos projetos, para a coluna fechar em 100%: o total do motor conta a pergunta ao portfólio uma vez só. */
export function projectRows(byProject: readonly ProjectUsage[]): ProjectRow[] {
  const whole = sumTokens(byProject);
  return sortByTokens(byProject).map((usage) => ({
    key: usage.projectId,
    name: usage.projectName,
    runs: usage.runs,
    calls: usage.calls,
    inputTokens: usage.inputTokens,
    outputTokens: usage.outputTokens,
    models: modelsOf(usage.byModel),
    percent: sharePercent(totalTokens(usage), whole),
    shareLabel: shareLabel(totalTokens(usage), whole)
  }));
}
