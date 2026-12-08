import { cn } from '@/shared/utils';

import styles from './RatioMeter.module.scss';

export interface RatioMeterProps {
  /** De 0 a 1; fora disso o valor é limitado às pontas. */
  value: number;
  /** O que a barra mede, para o leitor de tela. */
  label: string;
  /** O que a pessoa lê junto ao valor, quando "0,585" sozinho não basta. */
  valueText?: string;
  startLabel?: string;
  endLabel?: string;
  className?: string;
}

const clamp = (value: number) => Math.min(1, Math.max(0, value));

/**
 * Uma régua de 0 a 1 em tom neutro: mostra onde o valor cai entre as pontas, sem sugerir que perto de 1 é "bom". Quem
 * quiser classificar usa um selo ao lado, com a regra dita; a barra só situa o número.
 */
export function RatioMeter({ value, label, valueText, startLabel = '0', endLabel = '1', className }: RatioMeterProps) {
  const ratio = clamp(value);
  return (
    <div className={cn(styles.meter, className)}>
      <div
        className={styles.track}
        role="meter"
        aria-label={label}
        aria-valuemin={0}
        aria-valuemax={1}
        aria-valuenow={ratio}
        aria-valuetext={valueText}
      >
        <span className={styles.fill} style={{ inlineSize: `${ratio * 100}%` }} />
      </div>
      <div className={styles.ends} aria-hidden="true">
        <span>{startLabel}</span>
        <span>{endLabel}</span>
      </div>
    </div>
  );
}
