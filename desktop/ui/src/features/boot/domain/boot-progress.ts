import type { BootProgressEvent, BootRecord } from '@/shared/schema';

export type ProgressStepStatus = BootRecord['steps'][number]['status'];

export interface ProgressStep {
  id: string;
  title: string;
  status: ProgressStepStatus;
  summary: string;
}

/** O que o motor já confirmou de um pedido em andamento: o que está fazendo agora e os passos do plano. */
export interface BootProgress {
  /** O que o motor está fazendo, pelo último estado gravado; nulo antes do primeiro evento. */
  phase: 'interpreting' | 'planned' | 'executing' | null;
  steps: ProgressStep[];
}

export const EMPTY_PROGRESS: BootProgress = { phase: null, steps: [] };

const PHASE_LABEL: Record<NonNullable<BootProgress['phase']>, string> = {
  interpreting: 'Entendendo o pedido…',
  planned: 'Montando o plano…',
  executing: 'Executando os passos…'
};

/** A frase do que acontece agora; sem evento ainda, a que o pedido já tinha. */
export function progressLabel(progress: BootProgress, fallback: string): string {
  return progress.phase ? PHASE_LABEL[progress.phase] : fallback;
}

function withStep(steps: ProgressStep[], next: ProgressStep): ProgressStep[] {
  return steps.some((step) => step.id === next.id)
    ? steps.map((step) => (step.id === next.id ? next : step))
    : [...steps, next];
}

/** Aplica um evento do motor; um passo que o plano não trazia entra no fim, e nada é inventado. */
export function applyProgress(progress: BootProgress, event: BootProgressEvent): BootProgress {
  switch (event.type) {
    case 'boot.state': {
      const { state } = event.data;
      return state === 'interpreting' || state === 'planned' || state === 'executing'
        ? { ...progress, phase: state }
        : progress;
    }
    case 'boot.plan':
      return {
        ...progress,
        steps: event.data.steps.map(({ id, title, status, summary }) => ({ id, title, status, summary }))
      };
    case 'boot.step': {
      const { id, title, status, summary } = event.data;
      return { ...progress, steps: withStep(progress.steps, { id, title, status, summary }) };
    }
  }
}
