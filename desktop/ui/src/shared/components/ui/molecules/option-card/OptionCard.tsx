import { cn } from '@/shared/utils';
import { CheckCircleIcon } from '@mariliz/ui-kit';
import { Children, type ReactNode } from 'react';

import styles from './OptionCard.module.scss';

export interface OptionCardGroupProps {
  /** O nome do grupo: é o que o leitor de tela anuncia antes das opções. */
  legend: ReactNode;
  /** Quando o título da seção ao redor já diz o mesmo: o nome continua para o leitor de tela, só sai da vista. */
  hideLegend?: boolean;
  /** Uma linha que ajuda a escolher; fica sob o nome do grupo. */
  hint?: ReactNode;
  /** Desabilita todas as opções de uma vez (por exemplo, enquanto uma ação está em andamento). */
  disabled?: boolean;
  children: ReactNode;
  className?: string;
}

/** Uma escolha entre cartões: um `fieldset` com as opções em grade. Cada opção é um `OptionCard`. */
export function OptionCardGroup({
  legend,
  hideLegend = false,
  hint,
  disabled = false,
  children,
  className
}: OptionCardGroupProps) {
  return (
    <fieldset className={cn(styles.group, className)} disabled={disabled}>
      <legend className={cn(styles.legend, hideLegend && styles.hiddenLegend)}>{legend}</legend>
      {hint ? <p className={styles.hint}>{hint}</p> : null}
      <div className={styles.box}>
        <div className={styles.grid} data-count={Children.toArray(children).length}>
          {children}
        </div>
      </div>
    </fieldset>
  );
}

export interface OptionCardProps {
  /** O mesmo `name` em todas as opções do grupo: é ele que liga as setas do teclado. */
  name: string;
  value: string;
  checked: boolean;
  onSelect: (value: string) => void;
  /** Normalmente um `ProviderLogo` ou um ícone; decorativo, o nome vem escrito. */
  icon?: ReactNode;
  title: ReactNode;
  description?: ReactNode;
  /** O estado da opção (conectada, instalada…): faz parte do nome acessível, então nunca depende só da cor. */
  status?: ReactNode;
  /** Indisponível: aparece, mas não se escolhe. O `status` diz o porquê. */
  disabled?: boolean;
}

/**
 * Uma opção em cartão, com ícone, nome, descrição curta e estado. Por baixo é um botão de rádio de verdade: setas,
 * Tab e leitor de tela funcionam como em qualquer escolha única, e o cartão só desenha o que o navegador já sabe.
 */
export function OptionCard({
  name,
  value,
  checked,
  onSelect,
  icon,
  title,
  description,
  status,
  disabled = false
}: OptionCardProps) {
  return (
    <label className={cn(styles.card, checked && styles.checked, disabled && styles.disabled)}>
      <input
        type="radio"
        className={styles.input}
        name={name}
        value={value}
        checked={checked}
        disabled={disabled}
        onChange={() => onSelect(value)}
      />
      <span className={styles.top}>
        {icon ? (
          <span className={styles.icon} aria-hidden="true">
            {icon}
          </span>
        ) : null}
        <span className={styles.mark} aria-hidden="true">
          {checked ? <CheckCircleIcon sx={{ fontSize: 20 }} /> : <span className={styles.ring} />}
        </span>
      </span>
      <span className={styles.text}>
        <span className={styles.title}>{title}</span>
        {description ? <span className={styles.description}>{description}</span> : null}
      </span>
      {status ? <span className={styles.status}>{status}</span> : null}
    </label>
  );
}
