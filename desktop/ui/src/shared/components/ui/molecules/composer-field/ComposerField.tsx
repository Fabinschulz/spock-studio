import { cn } from '@/shared/utils';
import { TextField, type TextFieldProps } from '@mariliz/ui-kit';

import styles from './ComposerField.module.scss';

export interface ComposerFieldProps extends Omit<
  TextFieldProps,
  'multiline' | 'rows' | 'minRows' | 'maxRows' | 'fullWidth' | 'label' | 'variant' | 'select'
> {
  /** Nome acessível do campo. */
  label: string;
  /** Linhas antes de o campo passar a rolar por dentro. */
  maxRows?: number;
  'aria-describedby'?: string;
}

/**
 * Campo de mensagem da conversa: o `TextField` do ui-kit em várias linhas, que cresce com o texto até `maxRows`.
 * Sem contorno próprio, porque a superfície do compositor desenha o foco inteiro.
 */
export function ComposerField({
  label,
  maxRows = 10,
  className,
  slotProps,
  'aria-describedby': describedBy,
  ...rest
}: ComposerFieldProps) {
  return (
    <TextField
      {...rest}
      multiline
      minRows={1}
      maxRows={maxRows}
      fullWidth
      className={cn(styles.field, className)}
      slotProps={{
        ...slotProps,
        htmlInput: { 'aria-label': label, ...(describedBy ? { 'aria-describedby': describedBy } : {}) },
        input: { notched: false }
      }}
    />
  );
}
