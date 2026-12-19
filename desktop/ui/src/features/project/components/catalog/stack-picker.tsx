import { StackIcon } from '@/shared/components';
import { cn } from '@/shared/utils';

import type { StackChoice, StackOption } from '../../domain/catalog-stacks';
import styles from './stack-picker.module.scss';

export interface StackPickerEntry extends StackOption {
  count: number;
  /** A stack aparece no projeto aberto. */
  detected: boolean;
}

/**
 * A faixa de stacks da Biblioteca: escolher uma deixa só o que o Harness oferece para ela. Os botões são um grupo de
 * escolha única; a contagem e a marca "No projeto" ajudam a achar a stack que importa sem ler a lista inteira.
 */
export function StackPicker({
  options,
  value,
  onChange
}: {
  options: readonly StackPickerEntry[];
  value: StackChoice;
  onChange: (choice: StackChoice) => void;
}) {
  return (
    <div role="group" aria-label="Filtrar por stack" className={styles.picker}>
      {options.map((option) => {
        const selected = option.id === value;
        return (
          <button
            key={option.id}
            type="button"
            aria-pressed={selected}
            className={cn(styles.option, selected && styles.selected)}
            onClick={() => onChange(option.id)}
          >
            <StackIcon id={option.id} />
            <span className={styles.text}>
              <span className={styles.label}>{option.label}</span>
              {option.detected ? <span className={styles.detected}>No projeto</span> : null}
            </span>
            <span className={styles.count} aria-label={`${option.count} capacidades`}>
              {option.count}
            </span>
          </button>
        );
      })}
    </div>
  );
}
