import { cn } from '@/shared/utils';
import { Radio } from '@mariliz/ui-kit';
import { useId, type ReactNode } from 'react';

import styles from './SegmentedControl.module.scss';

export interface SegmentedOption<T extends string> {
  value: T;
  label: string;
  /** Decorativo: o nome da opção é `label`. */
  icon?: ReactNode;
  /** Uma frase sobre a opção, na dica. */
  hint?: string;
}

export interface SegmentedControlProps<T extends string> {
  /** O que se escolhe ("Visualização", "Densidade"). Nomeia o grupo. */
  label: string;
  value: T;
  options: readonly SegmentedOption<T>[];
  onChange: (value: T) => void;
  /** Só os ícones à vista; o rótulo continua sendo o nome e vira a dica. */
  iconOnly?: boolean;
  /** Mostra o nome do grupo antes das opções. */
  showLabel?: boolean;
  className?: string;
}

/**
 * Escolha exclusiva entre modos de ver o mesmo conteúdo (mapa ou lista, compacta ou detalhada). Não é filtro: não esconde
 * nada, por isso não tem a aparência do `FilterChip`. São `Radio` do kit, então as setas do teclado já trocam a opção.
 */
export function SegmentedControl<T extends string>({
  label,
  value,
  options,
  onChange,
  iconOnly = false,
  showLabel = false,
  className
}: SegmentedControlProps<T>) {
  const name = useId();
  return (
    <fieldset className={cn(styles.group, className)}>
      <legend className={showLabel ? styles.legend : 'visually-hidden'}>{label}</legend>
      <div className={styles.track}>
        {options.map((option) => {
          const checked = option.value === value;
          return (
            <Radio
              key={option.value}
              name={name}
              value={option.value}
              checked={checked}
              onChange={() => onChange(option.value)}
              labelProps={{
                className: cn(styles.option, checked && styles.selected),
                title: iconOnly ? (option.hint ? `${option.label}: ${option.hint}` : option.label) : option.hint
              }}
              label={
                <span className={styles.content}>
                  {option.icon ? (
                    <span className={styles.icon} aria-hidden="true">
                      {option.icon}
                    </span>
                  ) : null}
                  <span className={iconOnly && option.icon ? 'visually-hidden' : undefined}>{option.label}</span>
                </span>
              }
            />
          );
        })}
      </div>
    </fieldset>
  );
}
