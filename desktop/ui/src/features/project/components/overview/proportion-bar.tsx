import type { Tone } from '@mariliz/ui-kit';

import styles from './proportion-bar.module.scss';

export interface BarSegment {
  key: string;
  value: number;
  tone: Tone;
}

/**
 * Uma barra fina de proporções: um segmento por estado, lado a lado, cada um com a largura do que conta. Com `total`, o
 * resto fica vazio (gerenciadas de todas); sem ele, os segmentos ocupam a barra inteira (execuções por estado). É só
 * desenho: o número e o texto do indicador, ao lado, dizem o mesmo e são o que o leitor de tela lê.
 */
export function ProportionBar({ segments, total }: { segments: readonly BarSegment[]; total?: number }) {
  const whole = total ?? segments.reduce((sum, segment) => sum + segment.value, 0);
  if (whole <= 0) return null;

  return (
    <span className={styles.track} aria-hidden="true">
      {segments
        .filter((segment) => segment.value > 0)
        .map((segment) => (
          <span
            key={segment.key}
            className={`${styles.segment} ${styles[segment.tone]}`}
            style={{ inlineSize: `${(segment.value / whole) * 100}%` }}
          />
        ))}
    </span>
  );
}
