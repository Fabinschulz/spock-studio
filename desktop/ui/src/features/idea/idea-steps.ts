import type { WizardStep } from '@/shared/components';

export type IntroStepId = 'idea' | 'scope';
export type IdeaStepId = IntroStepId | 'specification' | 'architecture' | 'backlog' | 'save';

/** A ordem da tela: as duas perguntas que antecedem a geração, as três etapas e a gravação. */
export const IDEA_STEPS: readonly WizardStep[] = [
  { id: 'idea', label: 'Ideia' },
  { id: 'scope', label: 'Escopo' },
  { id: 'specification', label: 'Especificação' },
  { id: 'architecture', label: 'Arquitetura' },
  { id: 'backlog', label: 'Backlog' },
  { id: 'save', label: 'Gravar' }
];
