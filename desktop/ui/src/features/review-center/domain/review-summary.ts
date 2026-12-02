import { plural } from '@/shared/utils';

import type { ReviewSource, SourceState } from './review-item';

export const GROUP_TITLE: Record<ReviewSource, string> = {
  runs: 'Execuções esperando você',
  modernization: 'Plano de modernização',
  infrastructure: 'Aplicação de infraestrutura'
};

export interface ReviewSummary {
  total: number;
  loading: boolean;
  failed: boolean;
  /** Tudo lido, sem falha e sem nada esperando: é o único caso em que a tela pode dizer que está em dia. */
  clear: boolean;
}

export function summarize(states: readonly SourceState[]): ReviewSummary {
  const total = states.reduce((sum, state) => sum + (state.status === 'ready' ? state.items.length : 0), 0);
  const loading = states.some((state) => state.status === 'loading');
  const failed = states.some((state) => state.status === 'error');
  return { total, loading, failed, clear: !loading && !failed && total === 0 };
}

export function reviewTotalLabel(total: number): string {
  return total === 1 ? '1 coisa espera você.' : `${total} coisas esperam você.`;
}

/**
 * O aviso da barra de status e do menu conta só o que se lê sem custo, as execuções esperando aprovação: os planos são
 * lidos por projeto, ao abrir a tela. O texto diz exatamente isso, para o número não prometer mais que a tela confere.
 */
export function awaitingRunsLabel(count: number): string {
  return count === 1 ? '1 execução espera você' : `${count} execuções esperam você`;
}

const MINUTE = 60_000;
const HOUR = 60 * MINUTE;
const DAY = 24 * HOUR;

/** "há 5 min", "há 3 h", "há 2 dias"; nulo quando não há data ou ela não é uma data. `now` existe para o teste fixar o relógio. */
export function ageLabel(since: string | null, now: number = Date.now()): string | null {
  if (since === null) return null;
  const then = Date.parse(since);
  if (Number.isNaN(then)) return null;
  const elapsed = Math.max(0, now - then);
  if (elapsed < MINUTE) return 'agora há pouco';
  if (elapsed < HOUR) return `há ${Math.floor(elapsed / MINUTE)} min`;
  if (elapsed < DAY) return `há ${Math.floor(elapsed / HOUR)} h`;
  return `há ${plural(Math.floor(elapsed / DAY), 'dia', 'dias')}`;
}
