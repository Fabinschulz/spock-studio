import type { ReactNode } from 'react';

import type { StepIssue } from '@/shared/components/ui';

import type { JourneyStepId } from '../../domain/journey';

export interface JourneyFrameProps {
  step: JourneyStepId;
  issue?: StepIssue;
  /** Etapas que um atalho da segunda visita pulou: a trilha não as mostra como concluídas. */
  skipped?: readonly JourneyStepId[];
  /** Texto do Como funciona; default curto se omitido. */
  details?: ReactNode;
  /** Glance da etapa (MetricGrid + Como ler), entre o stepper e o corpo. */
  glance?: ReactNode;
  panel?: ReactNode;
  live?: boolean;
  /** Volta a uma etapa já concluída pelo stepper. Ausente quando voltar não faz sentido (execução em andamento ou concluída). */
  onSelectStep?: (step: JourneyStepId) => void;
  children: ReactNode;
}
