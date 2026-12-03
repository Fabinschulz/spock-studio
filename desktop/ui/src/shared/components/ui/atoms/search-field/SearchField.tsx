import { cn } from '@/shared/utils';
import { SearchIcon } from '@mariliz/ui-kit';
import { useId, type InputHTMLAttributes, type ReactNode } from 'react';

import styles from './SearchField.module.scss';

export interface SearchFieldProps extends Omit<InputHTMLAttributes<HTMLInputElement>, 'size' | 'type'> {
  /** Rótulo acessível; se omitido, usa o placeholder. */
  label?: string;
  /** Atalho só visual (ex.: "/"); o binding fica na tela que usa o campo. */
  shortcut?: ReactNode;
  density?: 'hero' | 'compact';
}

/** Campo de busca com ícone e atalho opcional, nos tokens do Workbench. */
export function SearchField({
  label,
  shortcut,
  density = 'hero',
  className,
  id,
  placeholder = 'Buscar',
  ...rest
}: SearchFieldProps) {
  const generatedId = useId();
  const fieldId = id ?? generatedId;

  return (
    <div className={cn(styles.wrap, density === 'compact' && styles.compact, className)}>
      <span className={styles.icon} aria-hidden="true">
        <SearchIcon fontSize="small" />
      </span>
      <label className="visually-hidden" htmlFor={fieldId}>
        {label ?? placeholder}
      </label>
      <input
        {...rest}
        id={fieldId}
        type="search"
        className={styles.input}
        placeholder={placeholder}
        autoComplete="off"
        spellCheck={false}
      />
      {shortcut ? (
        <kbd className={styles.shortcut} aria-hidden="true">
          {shortcut}
        </kbd>
      ) : null}
    </div>
  );
}
