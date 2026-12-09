import { cn } from '@/shared/utils';
import { Button, Tooltip, type ButtonProps } from '@mariliz/ui-kit';
import type { ReactNode } from 'react';

import styles from './IconAction.module.scss';

export interface IconActionProps extends Omit<ButtonProps, 'aria-label' | 'children' | 'variant' | 'title' | 'size'> {
  /** Nome acessível e texto da dica: um botão só de ícone sem nome não diz o que faz. */
  label: string;
  /** Atalho de teclado mostrado na dica (ex.: "Esc"). */
  shortcut?: string;
  size?: 'small' | 'medium';
  /** O ícone. Decorativo: o nome vem de `label`. */
  children: ReactNode;
}

/** Ação compacta só com ícone, sempre com nome acessível e dica. */
export function IconAction({
  label,
  shortcut,
  size = 'small',
  className,
  disabled,
  children,
  ...rest
}: IconActionProps) {
  const button = (
    <Button
      {...rest}
      type="button"
      variant="text"
      color="inherit"
      size={size}
      disabled={disabled}
      aria-label={label}
      className={cn(styles.icon, size === 'medium' && styles.medium, className)}
    >
      {children}
    </Button>
  );
  // Um botão desabilitado não dispara os eventos de que a dica precisa: o invólucro os recebe no lugar dele.
  return (
    <Tooltip title={shortcut ? `${label} (${shortcut})` : label}>
      {disabled ? <span className={styles.wrap}>{button}</span> : button}
    </Tooltip>
  );
}
