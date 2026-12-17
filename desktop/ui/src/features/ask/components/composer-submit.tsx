import { AppIcon } from '@/shared/components';
import { Button, Tooltip } from '@mariliz/ui-kit';

import styles from './request-composer.module.scss';

interface ComposerSubmitProps {
  /** Há um pedido em preparo que dá para parar: o botão passa a ser o de parar. */
  stoppable: boolean;
  /** O pedido de parar já foi feito e o motor ainda não respondeu. */
  stopping: boolean;
  /** O que foi escrito já pode ser enviado. */
  ready: boolean;
  preparing: boolean;
  onStop: () => void;
}

/** O botão só de ícone do compositor: enviar ou parar, sempre com nome e dica por teclado e foco. */
export function ComposerSubmit({ stoppable, stopping, ready, preparing, onStop }: ComposerSubmitProps) {
  const label = stoppable ? (stopping ? 'Parando' : 'Parar') : 'Enviar';
  const disabled = stoppable ? stopping : !ready;
  const button = stoppable ? (
    <Button
      type="button"
      variant="contained"
      size="medium"
      className={styles.send}
      aria-label={label}
      disabled={disabled}
      onClick={onStop}
    >
      <AppIcon name="stop" size="sm" />
    </Button>
  ) : (
    <Button
      type="submit"
      variant="contained"
      size="medium"
      className={styles.send}
      disabled={disabled}
      aria-label={label}
      aria-busy={preparing || undefined}
    >
      <AppIcon name="send" />
    </Button>
  );
  // Um botão desabilitado não dispara os eventos da dica: o invólucro os recebe no lugar dele.
  return <Tooltip title={label}>{disabled ? <span>{button}</span> : button}</Tooltip>;
}
