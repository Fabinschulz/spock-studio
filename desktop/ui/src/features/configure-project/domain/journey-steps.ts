import type { JourneyStepId } from './journey';

export const journeySteps = [
  { id: 'project', label: 'Projeto' },
  { id: 'model', label: 'Ambiente de IA' },
  { id: 'review', label: 'Revisão' },
  { id: 'run', label: 'Aplicação' },
  { id: 'result', label: 'Resultado' }
] as const satisfies readonly { id: JourneyStepId; label: string }[];
