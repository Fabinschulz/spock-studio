import { cn } from '@/shared/utils';
import { Radio } from '@mariliz/ui-kit';
import { useId, type ReactNode } from 'react';

import styles from './ChoiceTiles.module.scss';

export interface ChoiceTile<Value extends string> {
  value: Value;
  /** O nome acessível da opção: só o texto, para quem procura a opção pelo nome a achar. */
  label: string;
  /** O que a opção implica; entra como descrição do radio. Sem links aqui: o cartão inteiro seleciona. */
  description?: ReactNode;
  icon?: ReactNode;
  disabled?: boolean;
}

export interface ChoiceTilesProps<Value extends string> {
  legend: string;
  /** Some só da vista quando um título à mostra já diz o que se escolhe; o leitor de tela continua ouvindo a legenda. */
  hideLegend?: boolean;
  name: string;
  options: readonly ChoiceTile<Value>[];
  value: Value;
  onChange: (value: Value) => void;
  disabled?: boolean;
  className?: string;
}

/**
 * Uma escolha entre poucas opções que pedem explicação, em cartões lado a lado. Por baixo é um grupo de `Radio` do kit:
 * setas trocam a opção, Tab entra e sai do grupo e o estado se vê pelo ponto do radio e pela borda, não só pela cor.
 */
export function ChoiceTiles<Value extends string>({
  legend,
  hideLegend = false,
  name,
  options,
  value,
  onChange,
  disabled = false,
  className
}: ChoiceTilesProps<Value>) {
  const baseId = useId();

  return (
    <fieldset className={cn(styles.root, className)} disabled={disabled}>
      <legend className={hideLegend ? 'visually-hidden' : styles.legend}>{legend}</legend>
      <div className={styles.grid}>
        {options.map((option) => {
          const id = `${baseId}-${option.value}`;
          const descriptionId = `${id}-descricao`;
          const checked = option.value === value;
          return (
            <div
              key={option.value}
              className={cn(styles.tile, checked && styles.checked, (disabled || option.disabled) && styles.disabled)}
            >
              <Radio
                name={name}
                value={option.value}
                checked={checked}
                disabled={option.disabled}
                onChange={() => onChange(option.value)}
                labelProps={{ className: styles.hit }}
                slotProps={{ input: { 'aria-describedby': option.description ? descriptionId : undefined } }}
                label={
                  <span className={styles.label}>
                    {option.icon ? (
                      <span className={styles.icon} aria-hidden="true">
                        {option.icon}
                      </span>
                    ) : null}
                    <span className={styles.name}>{option.label}</span>
                  </span>
                }
              />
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
