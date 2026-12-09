import { cn } from '@/shared/utils';
import type { ButtonHTMLAttributes, ReactNode } from 'react';

import styles from './LinkButton.module.scss';

export interface LinkButtonProps extends Omit<ButtonHTMLAttributes<HTMLButtonElement>, 'type'> {
  /** Ícone antes do texto; decorativo, o nome acessível é o texto. */
  icon?: ReactNode;
  children: ReactNode;
}

/**
 * Ação com cara de link, para navegar ou revelar algo no próprio contexto ("Abrir Fontes externas", "Ver só
 * desatualizados"). Nunca é a ação principal: não compete com o botão preenchido da seção.
 */
export function LinkButton({ icon, children, className, ...rest }: LinkButtonProps) {
  return (
    <button {...rest} type="button" className={cn(styles.link, className)}>
      {icon ? (
        <span className={styles.icon} aria-hidden="true">
          {icon}
        </span>
      ) : null}
      {children}
    </button>
  );
}
