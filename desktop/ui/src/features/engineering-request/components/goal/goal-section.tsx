import { Button, TextFormField, useFormContext } from '@mariliz/ui-kit';

import { AppIcon } from '@/shared/components';

import { GOAL_EXAMPLES } from '../../domain/goal-examples';
import styles from './goal-section.module.scss';
import { RequestSection } from '../request-section';

/** Os exemplos só aparecem com o campo vazio: escolher um nunca apaga o que a pessoa já escreveu. */
function GoalExamples() {
  const { setValue } = useFormContext();
  return (
    <div className={styles.examples} role="group" aria-label="Exemplos de objetivo">
      <span className={styles.examplesLabel}>Comece por um exemplo:</span>
      {GOAL_EXAMPLES.map((example) => (
        <Button
          key={example}
          type="button"
          variant="outlined"
          color="inherit"
          size="small"
          className={styles.example}
          onClick={() => setValue('goal', example, { shouldValidate: true, shouldDirty: true })}
        >
          {example}
        </Button>
      ))}
    </div>
  );
}

/** O objetivo é o protagonista da tela: campo grande, contador discreto e, com o campo vazio, pontos de partida. */
export function GoalSection() {
  const { watch } = useFormContext();
  const goal = String(watch('goal') ?? '');
  const length = goal.trim().length;

  return (
    <RequestSection
      icon={<AppIcon name="goal" size="inherit" />}
      title="Objetivo"
      tag="required"
      hint="Diga o que precisa mudar ou ser analisado, e onde. Quanto mais concreto, melhor o planejamento."
    >
      <TextFormField
        name="goal"
        label="Objetivo"
        placeholder="Ex.: descrever impacto de alterar o contrato de autenticação"
        multiline
        minRows={6}
        fullWidth
        required
        helperText="Uma ou duas frases bastam. O pedido começa quando o objetivo estiver descrito."
      />
      <p className={styles.counter}>{length === 1 ? '1 caractere' : `${length} caracteres`}</p>
      {length === 0 ? <GoalExamples /> : null}
    </RequestSection>
  );
}
