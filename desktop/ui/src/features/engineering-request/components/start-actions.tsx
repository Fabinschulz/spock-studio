import { Button, Tooltip, useFormContext } from '@mariliz/ui-kit';

import { AppIcon } from '@/shared/components';

import styles from './start-actions.module.scss';

interface StartActionsProps {
  busy: boolean;
  reviewing: boolean;
  onReview: (goal: string) => void;
}

/**
 * Iniciar o pedido e ver o que seria enviado. Em janela larga fica na coluna do resumo; em estreita vira o rodapé fixo, e
 * o botão principal só habilita com o objetivo descrito.
 */
export function StartActions({ busy, reviewing, onReview }: StartActionsProps) {
  const { submitting, isValid, getValues } = useFormContext();
  const starting = busy || submitting;
  const disabled = starting || !isValid;

  return (
    <div className={styles.actions} role="group" aria-label="Ações do pedido">
      {isValid ? null : <p className={styles.hint}>Descreva o objetivo para iniciar ou ver o que será enviado.</p>}
      <Tooltip
        title="Mostra o que iria ao modelo e quanto custaria, sem iniciar nada."
        disabled={disabled || reviewing}
      >
        <Button
          type="button"
          variant="outlined"
          color="inherit"
          startIcon={<AppIcon name="search" size="sm" />}
          disabled={disabled || reviewing}
          onClick={() => onReview(String(getValues('goal')).trim())}
        >
          {reviewing ? 'Revisando…' : 'Ver o que será enviado'}
        </Button>
      </Tooltip>
      <Button type="submit" variant="contained" startIcon={<AppIcon name="run" size="sm" />} disabled={disabled}>
        {starting ? 'Iniciando…' : 'Iniciar pedido'}
      </Button>
    </div>
  );
}
