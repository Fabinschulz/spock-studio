import { Disclosure, RatioMeter, StatusChip, SurfaceCard } from '@/shared/components';
import type { ModelBudget } from '@/shared/schema';
import { Button, ChatIcon, MinusIcon, PlusIcon, TextField, WorkflowIcon } from '@mariliz/ui-kit';
import { useState, type ElementType } from 'react';

import {
  describeRange,
  formatTokens,
  isWithinRange,
  positionInRange,
  readTokens,
  stepTokens
} from '../domain/budget-draft';
import type { Feedback } from '../hooks/use-model-settings';
import { useRefocus } from '../hooks/use-refocus';
import { ActionFeedback } from './action-feedback';
import styles from './budget-card.module.scss';

interface BudgetCardProps {
  budget: ModelBudget;
  busy: boolean;
  feedback: Feedback | null;
  /** `null` volta o teto ao padrão. */
  onSave: (budget: ModelBudget, tokens: number | null) => Promise<boolean>;
}

const PURPOSE_ICON: Record<string, ElementType> = { workflow: WorkflowIcon, assistant: ChatIcon };

/** Um teto de tokens: o que vale hoje, o padrão e a faixa à vista; o campo edita um rascunho que só vale ao salvar. */
export function BudgetCard({ budget, busy, feedback, onSave }: BudgetCardProps) {
  const { target, after } = useRefocus<HTMLInputElement>(busy);
  const [text, setText] = useState(String(budget.tokens));
  const [shown, setShown] = useState(budget.tokens);
  // O motor devolveu outro valor (salvou ou voltou ao padrão): o campo passa a mostrar o que vale, sem remontar o cartão.
  if (shown !== budget.tokens) {
    setShown(budget.tokens);
    setText(String(budget.tokens));
  }

  const Icon = PURPOSE_ICON[budget.purpose];
  const tokens = readTokens(text);
  const valid = isWithinRange(tokens, budget);
  const pending = text.trim() !== String(budget.tokens);
  const range = describeRange(budget);

  const save = () => {
    if (valid && pending && !busy) void after(onSave(budget, tokens === budget.defaultTokens ? null : tokens));
  };

  return (
    <li>
      <SurfaceCard className={styles.card} aria-label={budget.label}>
        <header className={styles.header}>
          {Icon ? <Icon sx={{ fontSize: 20 }} aria-hidden="true" className={styles.icon} /> : null}
          <h3 className={styles.name}>{budget.label}</h3>
          {pending ? (
            <StatusChip tone="warning">Alteração não salva</StatusChip>
          ) : (
            <StatusChip tone={budget.isDefault ? 'neutral' : 'info'}>
              {budget.isDefault ? 'Padrão' : 'Personalizado'}
            </StatusChip>
          )}
        </header>

        <dl className={styles.facts}>
          <div className={styles.fact}>
            <dt>Configurado</dt>
            <dd className={styles.current}>{formatTokens(budget.tokens)}</dd>
          </div>
          <div className={styles.fact}>
            <dt>Padrão</dt>
            <dd>{formatTokens(budget.defaultTokens)}</dd>
          </div>
          <div className={styles.fact}>
            <dt>Faixa permitida</dt>
            <dd>
              {formatTokens(budget.minTokens)} a {formatTokens(budget.maxTokens)}
            </dd>
          </div>
        </dl>

        <form
          className={styles.form}
          noValidate
          onSubmit={(event) => {
            event.preventDefault();
            save();
          }}
        >
          <div className={styles.editor}>
            <Button
              type="button"
              variant="outlined"
              color="inherit"
              disabled={busy}
              aria-label={`Diminuir o teto de ${budget.label}`}
              onClick={() => setText(String(stepTokens(text, budget, -1)))}
            >
              <MinusIcon fontSize="small" />
            </Button>
            <TextField
              className={styles.field}
              label={`${budget.label} (tokens por execução)`}
              size="small"
              fullWidth
              inputMode="numeric"
              inputRef={target}
              value={text}
              disabled={busy}
              error={!valid}
              helperText={valid ? undefined : `Use um número inteiro. ${range}`}
              onChange={(event) => setText(event.target.value)}
            />
            <Button
              type="button"
              variant="outlined"
              color="inherit"
              disabled={busy}
              aria-label={`Aumentar o teto de ${budget.label}`}
              onClick={() => setText(String(stepTokens(text, budget, 1)))}
            >
              <PlusIcon fontSize="small" />
            </Button>
          </div>

          <RatioMeter
            value={positionInRange(valid ? tokens : budget.tokens, budget)}
            label={`Posição do teto de ${budget.label} na faixa permitida`}
            valueText={`${formatTokens(valid ? tokens : budget.tokens)} tokens`}
            startLabel={formatTokens(budget.minTokens)}
            endLabel={formatTokens(budget.maxTokens)}
          />

          <div className={styles.actions}>
            {budget.isDefault ? null : (
              <Button
                type="button"
                variant="outlined"
                disabled={busy}
                aria-label={`Voltar o teto de ${budget.label} ao padrão`}
                onClick={() => void after(onSave(budget, null))}
              >
                Voltar ao padrão
              </Button>
            )}
            <Button
              type="submit"
              variant="contained"
              disabled={busy || !valid || !pending}
              aria-label={`Salvar o teto de ${budget.label}`}
            >
              Salvar teto
            </Button>
          </div>
        </form>

        <ActionFeedback feedback={feedback} target={`budget:${budget.purpose}`} />

        <Disclosure summary="O que entra neste limite">
          <p className={styles.explanation}>{budget.description}</p>
        </Disclosure>
      </SurfaceCard>
    </li>
  );
}
