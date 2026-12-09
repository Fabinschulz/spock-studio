import { WizardSteps, type WizardStep } from '@/shared/components';

export type GeneratePhase = 'design' | 'review' | 'saved';

const STEPS: readonly WizardStep[] = [
  { id: 'design', label: 'Desenhar' },
  { id: 'review', label: 'Verificar e revisar' },
  { id: 'saved', label: 'Gravado no projeto' }
];

interface GenerateProgressProps {
  phase: GeneratePhase;
  /** O desenho não passou nas verificações: a etapa de revisão aparece com erro. */
  failed: boolean;
  /** Da revisão, a etapa concluída "Desenhar" vira um atalho de volta, com o que foi digitado. */
  onBack: () => void;
}

/** Onde a pessoa está no desenho: o formulário, a revisão do que o motor montou ou o que já foi gravado. */
export function GenerateProgress({ phase, failed, onBack }: GenerateProgressProps) {
  return (
    <WizardSteps
      steps={STEPS}
      currentId={phase}
      label="Etapas do desenho da infraestrutura"
      issue={failed ? { stepId: 'review', kind: 'error' } : undefined}
      onSelect={phase === 'review' ? (id) => id === 'design' && onBack() : undefined}
    />
  );
}
