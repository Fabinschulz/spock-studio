import { cn } from '@/shared/utils';
import { InputBase, type InputBaseProps } from '@mui/material';

import styles from './ComposerField.module.scss';

export interface ComposerFieldProps extends Omit<
  InputBaseProps,
  'multiline' | 'rows' | 'minRows' | 'maxRows' | 'fullWidth' | 'inputProps'
> {
  /** Nome acessível do campo. */
  label: string;
  /** Linhas antes de o campo passar a rolar por dentro. */
  maxRows?: number;
  'aria-describedby'?: string;
}

/**
 * Campo de mensagem da conversa: InputBase do MUI em várias linhas, que cresce com o texto até `maxRows`.
 * Sem contorno próprio, porque a superfície do compositor desenha o foco inteiro.
 */
export function ComposerField({
  label,
  maxRows = 10,
  className,
  'aria-describedby': describedBy,
  ...rest
}: ComposerFieldProps) {
  return (
    <InputBase
      {...rest}
      multiline
      minRows={1}
      maxRows={maxRows}
      fullWidth
      className={cn(styles.field, className)}
      inputProps={{ 'aria-label': label, ...(describedBy ? { 'aria-describedby': describedBy } : {}) }}
    />
  );
}
