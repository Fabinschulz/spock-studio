import { InputField, type InputFieldProps } from '../input-field';
import { AppIcon } from '../app-icon';
import { cn } from '@/shared/utils';
import { InputAdornment } from '@mui/material';

import type { InputHTMLAttributes, ReactNode } from 'react';

import styles from './SearchField.module.scss';

export interface SearchFieldProps extends Omit<InputHTMLAttributes<HTMLInputElement>, 'size' | 'type' | 'color'> {
  /** Rótulo acessível; se omitido, usa o placeholder. */
  label?: string;
  /** Atalho só visual (ex.: "/"); o binding fica na tela que usa o campo. */
  shortcut?: ReactNode;
  density?: 'hero' | 'compact';
}

/** Campo de busca: o `InputField` do app com a lupa à esquerda, atalho opcional e rótulo só para leitores de tela. */
export function SearchField({
  label,
  shortcut,
  density = 'hero',
  className,
  id,
  placeholder = 'Buscar',
  value,
  defaultValue,
  onChange,
  onKeyDown,
  onFocus,
  onBlur,
  disabled,
  name,
  ...htmlInput
}: SearchFieldProps) {
  return (
    <InputField
      id={id}
      name={name}
      type="search"
      size={density === 'compact' ? 'small' : 'medium'}
      fullWidth
      className={cn(styles.field, className)}
      placeholder={placeholder}
      value={value}
      defaultValue={defaultValue}
      onChange={onChange as InputFieldProps['onChange']}
      onKeyDown={onKeyDown as InputFieldProps['onKeyDown']}
      onFocus={onFocus as InputFieldProps['onFocus']}
      onBlur={onBlur as InputFieldProps['onBlur']}
      disabled={disabled}
      autoComplete="off"
      slotProps={{
        htmlInput: { ...htmlInput, 'aria-label': label ?? placeholder, spellCheck: false },
        input: {
          startAdornment: (
            <InputAdornment position="start" aria-hidden="true">
              <AppIcon name="search" size="lg" />
            </InputAdornment>
          ),
          endAdornment: shortcut ? (
            <InputAdornment position="end" aria-hidden="true">
              <kbd className={styles.shortcut}>{shortcut}</kbd>
            </InputAdornment>
          ) : undefined
        }
      }}
    />
  );
}
