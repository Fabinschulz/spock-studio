import { cn } from '@/shared/utils';
import { SelectField, type SelectFieldProps } from '@mariliz/ui-kit';

import styles from './SelectInput.module.scss';

export type SelectInputProps = SelectFieldProps;

/**
 * O select do app: o `SelectField` do ui-kit com opções, menu, teclado e validação intactos, e o mesmo visual do
 * `InputField`. O kit não repassa `className` ao `FormControl`, por isso o visual vai num invólucro sem caixa própria.
 */
export function SelectInput({ className, size = 'small', ...rest }: SelectInputProps) {
  return (
    <div className={cn(styles.field, className)}>
      <SelectField {...rest} size={size} notched={false} />
    </div>
  );
}
