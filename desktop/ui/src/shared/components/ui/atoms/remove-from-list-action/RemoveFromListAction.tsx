import { AppIcon } from '../app-icon';
import { cn } from '@/shared/utils';
import { Button, Tooltip } from '@mariliz/ui-kit';

import styles from './RemoveFromListAction.module.scss';

export interface RemoveFromListActionProps {
  /** O nome do item, para o leitor de tela saber qual linha sai: vários botões iguais numa lista não dizem nada. */
  itemLabel: string;
  onRemove: () => void;
  disabled?: boolean;
  className?: string;
}

/**
 * Tira um item de uma lista de tela, e só da lista: o projeto, a execução ou a tarefa de origem continuam onde estão.
 * Quem usa mostra o aviso com "Desfazer"; excluir de verdade é outra ação, com confirmação própria.
 */
export function RemoveFromListAction({ itemLabel, onRemove, disabled, className }: RemoveFromListActionProps) {
  const button = (
    <Button
      type="button"
      variant="text"
      color="inherit"
      size="small"
      disabled={disabled}
      aria-label={`Remover da lista: ${itemLabel}`}
      className={cn(styles.action, className)}
      onClick={onRemove}
    >
      <AppIcon name="remove" size="lg" />
    </Button>
  );
  // Um botão desabilitado não dispara os eventos de que a dica precisa: o invólucro os recebe no lugar dele.
  return (
    <Tooltip title="Remover da lista">{disabled ? <span className={styles.wrap}>{button}</span> : button}</Tooltip>
  );
}
