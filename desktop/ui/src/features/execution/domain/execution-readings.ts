import { plural } from '@/shared/utils';

export interface ExecutionGlanceCounts {
  stages: number;
  timeline: number;
  evidence: number;
  modelCalls: number | null;
  tokens: number | null;
}

export function executionGlanceSummary(counts: ExecutionGlanceCounts): string {
  const parts = [
    plural(counts.stages, 'etapa no acompanhamento', 'etapas no acompanhamento'),
    plural(counts.timeline, 'evento na linha do tempo', 'eventos na linha do tempo'),
    plural(counts.evidence, 'evidencia', 'evidencias')
  ];
  if (counts.modelCalls === null) {
    parts.push('uso do modelo ainda sem contagem');
  } else {
    parts.push(
      `${plural(counts.modelCalls, 'chamada ao modelo', 'chamadas ao modelo')}${
        counts.tokens === null ? '' : ` (${counts.tokens} tokens)`
      }`
    );
  }
  return `${parts.join('; ')}.`;
}

export function stagesHint(count: number): string {
  return count === 0 ? 'Nenhuma ainda' : 'No acompanhamento';
}

export function timelineHint(count: number): string {
  return count === 0 ? 'Sem eventos' : 'O que aconteceu';
}

export function evidenceHint(count: number): string {
  return count === 0 ? 'Nenhuma' : 'Trechos e arquivos';
}

export function modelHint(calls: number | null, tokens: number | null): string {
  if (calls === null) return 'Sem uso contado';
  if (tokens === null) return plural(calls, 'chamada', 'chamadas');
  return `${tokens} tokens`;
}
