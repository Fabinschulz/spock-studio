import { cn } from '@/shared/utils';
import { useId, type ReactNode, type Ref } from 'react';

import { AppIcon } from '../../atoms/app-icon';
import styles from './CheckTiles.module.scss';

export interface CheckTile<Value extends string> {
  value: Value;
  /** O nome acessível da opção: só o texto. */
  label: string;
  /** O que a opção implica; entra como descrição do checkbox. Sem links aqui: o cartão inteiro marca e desmarca. */
  description?: ReactNode;
  icon?: ReactNode;
}

export interface CheckTilesProps<Value extends string> {
  legend: string;
  hideLegend?: boolean;
  options: readonly CheckTile<Value>[];
  value: readonly Value[];
  onChange: (value: Value[]) => void;
  /** Texto curto sob a legenda: diz que dá para combinar as opções. */
  hint?: string;
  /** `large` é para a escolha que ocupa a tela inteira (primeira abertura); o padrão cabe numa seção de formulário. */
  size?: 'default' | 'large';
  className?: string;
  ref?: Ref<HTMLFieldSetElement>;
}

/**
 * Uma escolha de uma ou mais opções que pedem explicação, em cartões lado a lado. O irmão do `ChoiceTiles` para seleção
 * múltipla: por baixo são checkboxes nativos, Tab passa de um a outro, Espaço marca, e o estado se vê pela marca e pela
 * borda, não só pela cor.
 */
export function CheckTiles<Value extends string>({
  legend,
  hideLegend = false,
  options,
  value,
  onChange,
  hint,
  size = 'default',
  className,
  ref
}: CheckTilesProps<Value>) {
  const baseId = useId();
  const hintId = `${baseId}-dica`;
  const toggle = (option: Value) =>
    onChange(
      value.includes(option)
        ? value.filter((item) => item !== option)
        : options.map((item) => item.value).filter((item) => item === option || value.includes(item))
    );

  return (
    <fieldset
      ref={ref}
      className={cn(styles.root, size === 'large' && styles.large, className)}
      aria-describedby={hint ? hintId : undefined}
    >
      <legend className={hideLegend ? 'visually-hidden' : styles.legend}>{legend}</legend>
      {hint ? (
        <p id={hintId} className={styles.hint}>
          {hint}
        </p>
      ) : null}
      <div className={styles.grid}>
        {options.map((option) => {
          const id = `${baseId}-${option.value}`;
          const descriptionId = `${id}-descricao`;
          const checked = value.includes(option.value);
          return (
            <div key={option.value} className={cn(styles.tile, checked && styles.checked)} data-tile>
              <input
                id={id}
                type="checkbox"
                className={styles.input}
                value={option.value}
                checked={checked}
                aria-describedby={option.description ? descriptionId : undefined}
                onChange={() => toggle(option.value)}
              />
              <span className={styles.mark} aria-hidden="true">
                {checked ? <AppIcon name="check" size="sm" /> : null}
              </span>
              <label htmlFor={id} className={styles.label}>
                {option.icon ? (
                  <span className={styles.icon} aria-hidden="true">
                    {option.icon}
                  </span>
                ) : null}
                <span className={styles.name}>{option.label}</span>
              </label>
              {option.description ? (
                <div id={descriptionId} className={styles.description}>
                  {option.description}
                </div>
              ) : null}
            </div>
          );
        })}
      </div>
    </fieldset>
  );
}
