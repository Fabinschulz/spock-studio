import type { ReviewSource, SourceState } from './review-item';

export interface ReviewGlanceCounts {
  executions: number | null;
  modernization: number | null;
  infrastructure: number | null;
  urgent: number;
  failedSources: number;
}

function countReady(state: SourceState): number | null {
  if (state.status === 'ready') return state.items.length;
  if (state.status === 'error') return null;
  return null;
}

function urgentOf(state: SourceState): number {
  return state.status === 'ready' ? state.items.filter((item) => item.urgent).length : 0;
}

/** Contagens por origem a partir do que ja foi lido; Sem dado quando a origem falhou. */
export function glanceFromSources(
  bySource: Partial<Record<ReviewSource, SourceState>>,
  hasProject: boolean
): ReviewGlanceCounts {
  const runs = bySource.runs;
  const modernization = hasProject ? bySource.modernization : undefined;
  const infrastructure = hasProject ? bySource.infrastructure : undefined;

  let failedSources = 0;
  for (const state of [runs, modernization, infrastructure]) {
    if (state?.status === 'error') failedSources += 1;
  }

  return {
    executions: runs ? countReady(runs) : null,
    modernization: hasProject ? (modernization ? countReady(modernization) : null) : null,
    infrastructure: hasProject ? (infrastructure ? countReady(infrastructure) : null) : null,
    urgent: [runs, modernization, infrastructure].reduce((sum, state) => sum + (state ? urgentOf(state) : 0), 0),
    failedSources
  };
}

export function reviewGlanceSummary(counts: ReviewGlanceCounts, hasProject: boolean): string {
  const parts: string[] = [];
  if (counts.executions === null) parts.push('execucoes sem leitura');
  else parts.push(`${counts.executions} em execucoes`);
  if (hasProject) {
    if (counts.modernization === null) parts.push('modernizacao sem leitura');
    else parts.push(`${counts.modernization} no plano`);
    if (counts.infrastructure === null) parts.push('infraestrutura sem leitura');
    else parts.push(`${counts.infrastructure} em infraestrutura`);
  }
  if (counts.urgent > 0) parts.push(`${counts.urgent} urgentes`);
  if (counts.failedSources > 0) parts.push(`${counts.failedSources} origem(ns) com falha`);
  return `${parts.join('; ')}.`;
}
