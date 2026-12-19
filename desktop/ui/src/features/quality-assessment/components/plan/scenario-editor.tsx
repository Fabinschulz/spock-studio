import { InputField, SelectInput, StatusChip } from '@/shared/components';
import type { PlanScenario, PlanStep } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useState } from 'react';

import { CRITICALITIES, criticalityLabel, criticalityTone } from '../../domain/labels';
import { describeStep, isExpectation, type ScenarioMeta } from '../../domain/plan-draft';
import styles from './plan.module.scss';
import commonStyles from '../common/common.module.scss';
import { StepForm } from './step-form';

interface ScenarioEditorProps {
  scenario: PlanScenario;
  /** Sem edição quando a avaliação não está aberta ou há uma execução rodando. */
  readOnly: boolean;
  onRetitle: (title: string) => void;
  onMeta: (patch: ScenarioMeta) => void;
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
  onMeta,
  onRemove,
  onRemoveStep,
  onMoveStep,
  onAddStep
}: ScenarioEditorProps) {
  const [adding, setAdding] = useState(false);
  // O que a pessoa digita nos critérios tem linhas em branco no meio da edição, e o plano guarda só as preenchidas: o texto
  // digitado vale enquanto disser o mesmo que o plano, e uma releitura (descartar as alterações, por exemplo) o substitui.
  const stored = (scenario.acceptance ?? []).join('\n');
  const [typed, setTyped] = useState(stored);
  const keepTyped =
    typed
      .split('\n')
      .filter((line) => line.trim() !== '')
      .join('\n') === stored;
  const last = scenario.steps.length - 1;

  return (
    <section className={styles.scenario} aria-label={`Cenário ${scenario.title}`}>
      <div className={commonStyles.row}>
        <InputField
          label="Título do cenário"
          size="small"
          value={scenario.title}
          disabled={readOnly}
          onChange={(event) => onRetitle(event.target.value)}
          slotProps={{ htmlInput: { 'aria-label': `Título do cenário ${scenario.id}` } }}
        />
        <span className={commonStyles.mono}>{scenario.id}</span>
        {scenario.criticality ? (
          <StatusChip tone={criticalityTone(scenario.criticality)}>
            {`Criticidade ${criticalityLabel(scenario.criticality).toLowerCase()}`}
          </StatusChip>
        ) : null}
        {scenario.writes.length > 0 ? <StatusChip tone="warning">Escreve na aplicação</StatusChip> : null}
      </div>
      {scenario.origin ? <p className={commonStyles.muted}>{`Origem: ${scenario.origin}`}</p> : null}
      {scenario.writes.length > 0 ? (
        <p className={commonStyles.muted}>
          {`Declara: ${scenario.writes.map((write) => `${write.method} ${write.path}`).join(', ')}. Só roda se você confirmar o cenário na hora de executar.`}
        </p>
      ) : null}

      <details className={styles.scenarioWhy}>
        <summary>
          {scenario.objective || scenario.risk || scenario.acceptance?.length
            ? `Por que existe: objetivo, risco e critérios de ${scenario.title}`
            : `Dizer por que ${scenario.title} existe (objetivo, risco, critérios)`}
        </summary>
        <div className={commonStyles.stack}>
          <SelectInput
            label={`Criticidade de ${scenario.title}`}
            size="small"
            value={scenario.criticality ?? ''}
            disabled={readOnly}
            onChange={(event) => onMeta({ criticality: String(event.target.value) })}
            options={[{ label: 'Sem criticidade dita', value: '' }, ...CRITICALITIES]}
          />
          <InputField
            label="Objetivo"
            size="small"
            value={scenario.objective ?? ''}
            disabled={readOnly}
            onChange={(event) => onMeta({ objective: event.target.value })}
            helperText="O que este cenário quer provar, em uma frase."
            slotProps={{ htmlInput: { 'aria-label': `Objetivo de ${scenario.title}`, maxLength: 300 } }}
          />
          <InputField
            label="Risco"
            size="small"
            value={scenario.risk ?? ''}
            disabled={readOnly}
            onChange={(event) => onMeta({ risk: event.target.value })}
            helperText="O que acontece se isto quebrar sem ninguém ver."
            slotProps={{ htmlInput: { 'aria-label': `Risco de ${scenario.title}`, maxLength: 300 } }}
          />
          <InputField
            label="Critérios de aceite"
            size="small"
            multiline
            minRows={2}
            value={keepTyped ? typed : stored}
            disabled={readOnly}
            onChange={(event) => {
              setTyped(event.target.value);
              onMeta({ acceptance: event.target.value });
            }}
            helperText="Um critério por linha. São o que a pessoa confere ao ler o resultado; o motor não os executa."
            slotProps={{ htmlInput: { 'aria-label': `Critérios de aceite de ${scenario.title}` } }}
          />
        </div>
      </details>

      <ol className={styles.steps}>
        {scenario.steps.map((step, index) => (
          <li key={`${index}-${step.kind}`} className={styles.step}>
            <span className={styles.stepText}>
              {isExpectation(step.kind) ? <StatusChip tone="info">Afirma</StatusChip> : null} {describeStep(step)}
            </span>
            {readOnly ? null : (
              <span className={commonStyles.actions}>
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
        <div className={commonStyles.actions}>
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
