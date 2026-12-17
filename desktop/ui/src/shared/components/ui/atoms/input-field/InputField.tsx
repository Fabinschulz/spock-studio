import { cn } from '@/shared/utils';
import { TextField, type TextFieldProps } from '@mariliz/ui-kit';

import styles from './InputField.module.scss';

export type InputFieldProps = TextFieldProps;

type Slot = NonNullable<TextFieldProps['slotProps']>[keyof NonNullable<TextFieldProps['slotProps']>];

// O slot pode vir como objeto ou como função do estado; o padrão daqui vale só para o que quem usa não decidiu.
function withDefaults<T extends Slot>(slot: T | undefined, defaults: Record<string, unknown>): T {
  if (typeof slot === 'function') {
    return ((state: unknown) => ({ ...defaults, ...(slot as (s: unknown) => object)(state) })) as T;
  }
  return { ...defaults, ...(slot as object | undefined) } as T;
}

/**
 * O campo de texto do app (linha única, várias linhas, senha, número, select): o `TextField` do ui-kit com o
 * comportamento intacto e o visual do campo da conversa. O rótulo fica sempre acima, fora da borda.
 */
export function InputField({ className, size = 'small', slotProps, ...rest }: InputFieldProps) {
  return (
    <TextField
      {...rest}
      size={size}
      className={cn(styles.field, className)}
      slotProps={{
        ...slotProps,
        inputLabel: withDefaults(slotProps?.inputLabel, { shrink: true }),
        input: withDefaults(slotProps?.input, { notched: false })
      }}
    />
  );
}
