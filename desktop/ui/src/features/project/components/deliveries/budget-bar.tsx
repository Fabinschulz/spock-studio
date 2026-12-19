import styles from './budget-bar.module.scss';

interface BudgetBarProps {
  /** De 0 a 1; nulo quando não há orçamento a que comparar. */
  ratio: number | null;
  label: string;
  /** O que a barra diz em palavras, para o leitor de tela. */
  text: string;
  /** Dentro de um botão a barra só enfeita: o texto ao lado já diz o número. */
  decorative?: boolean;
}

/** Barra fina de uso do orçamento de tokens, sempre acompanhada do número em texto. */
export function BudgetBar({ ratio, label, text, decorative = false }: BudgetBarProps) {
  const value = ratio ?? 0;
  const fill = <span className={styles.fill} style={{ inlineSize: `${value * 100}%` }} />;
  if (decorative) {
    return (
      <span className={styles.track} aria-hidden="true">
        {fill}
      </span>
    );
  }
  return (
    <span
      className={styles.track}
      role="meter"
      aria-label={label}
      aria-valuemin={0}
      aria-valuemax={1}
      aria-valuenow={value}
      aria-valuetext={text}
    >
      {fill}
    </span>
  );
}
