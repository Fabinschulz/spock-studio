import { StatusChip } from '@/shared/components';
import type { PlanScenario, PlanStep } from '@/shared/schema';
import { Button, TextField } from '@mariliz/ui-kit';
import { useState } from 'react';

import { describeStep, isExpectation } from '../domain/plan-draft';
import styles from './assessment.module.scss';
import { StepForm } from './step-form';

interface ScenarioEditorProps {
  scenario: PlanScenario;
  /** Sem edição quando a avaliação não está aberta ou há uma execução rodando. */
  readOnly: boolean;
  onRetitle: (title: string) => void;
  onRemove: () => void;
  onRemoveStep: (index: number) => void;
  onMoveStep: (index: number, direction: -1 | 1) => void;
  onAddStep: (step: PlanStep) => void;
}

/**
 * Um cenário do plano, em frases: a pessoa lê o que será feito na aplicação, tira o que não quer, muda a ordem e acrescenta
 * passos. Os passos que afirmam algo vêm marcados, porque é neles que o cenário passa ou falha.
 */
export function ScenarioEditor({
  scenario,
  readOnly,
  onRetitle,
  onRemove,
  onRemoveStep,
  onMoveStep,
  onAddStep
}: ScenarioEditorProps) {
  const [adding, setAdding] = useState(false);
  const last = scenario.steps.length - 1;

  return (
    <section className={styles.scenario} aria-label={`Cenário ${scenario.title}`}>
      <div className={styles.row}>
        <TextField
          label="Título do cenário"
          size="small"
          value={scenario.title}
          disabled={readOnly}
          onChange={(event) => onRetitle(event.target.value)}
          slotProps={{ htmlInput: { 'aria-label': `Título do cenário ${scenario.id}` } }}
        />
        <span className={styles.mono}>{scenario.id}</span>
        {scenario.writes.length > 0 ? <StatusChip tone="warning">Escreve na aplicação</StatusChip> : null}
      </div>
      {scenario.writes.length > 0 ? (
        <p className={styles.muted}>
          {`Declara: ${scenario.writes.map((write) => `${write.method} ${write.path}`).join(', ')}. Só roda se você confirmar o cenário na hora de executar.`}
        </p>
      ) : null}

      <ol className={styles.steps}>
        {scenario.steps.map((step, index) => (
          <li key={`${index}-${step.kind}`} className={styles.step}>
            <span className={styles.stepText}>
              {isExpectation(step.kind) ? <StatusChip tone="info">Afirma</StatusChip> : null} {describeStep(step)}
            </span>
            {readOnly ? null : (
              <span className={styles.actions}>
                <Button
                  type="button"
                  variant="text"
                  size="small"
                  disabled={index === 0}
                  aria-label={`Subir o passo ${index + 1} de ${scenario.title}`}
                  onClick={() => onMoveStep(index, -1)}
                >
                  Subir
                </Button>
                <Button
                  type="button"
                  variant="text"
                  size="small"
                  disabled={index === last}
                  aria-label={`Descer o passo ${index + 1} de ${scenario.title}`}
                  onClick={() => onMoveStep(index, 1)}
                >
                  Descer
                </Button>
                <Button
                  type="button"
                  variant="text"
                  size="small"
                  aria-label={`Remover o passo ${index + 1} de ${scenario.title}`}
                  onClick={() => onRemoveStep(index)}
                >
                  Remover
                </Button>
              </span>
            )}
          </li>
        ))}
      </ol>

      {readOnly ? null : adding ? (
        <StepForm
          scenarioTitle={scenario.title}
          onAdd={(step) => {
            onAddStep(step);
            setAdding(false);
          }}
          onCancel={() => setAdding(false)}
        />
      ) : (
        <div className={styles.actions}>
          <Button type="button" variant="outlined" size="small" onClick={() => setAdding(true)}>
            {`Acrescentar passo em ${scenario.title}`}
          </Button>
          <Button type="button" variant="text" size="small" onClick={onRemove}>
            {`Remover o cenário ${scenario.title}`}
          </Button>
        </div>
      )}
    </section>
  );
}
