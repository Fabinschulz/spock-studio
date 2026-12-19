import { plural } from '@/shared/utils';

export interface ExecutionGlanceCounts {
  stages: number;
  timeline: number;
  evidence: number;
  modelCalls: number | null;
  tokens: number | null;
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
