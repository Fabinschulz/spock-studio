import { Disclosure, type Tone } from '@mariliz/ui-kit';
import type { ReactNode } from 'react';

import { RatioMeter } from '../../atoms/ratio-meter';
import { StatusLabel } from '../../atoms/status-label';
import styles from './MetricInsight.module.scss';

export interface MetricReference {
  /** O valor da âncora, como aparece na tela ("0,500"). */
  at: string;
  text: string;
}

export interface MetricChange {
  text: string;
  tone: Tone;
}

export interface MetricInsightProps {
  label: string;
  /** O número já formatado. */
  value: string;
  /** Uma frase com o que este valor quer dizer para esta medição. */
  reading: ReactNode;
  /** Quando a métrica vai de 0 a 1, a régua situa o valor; sem ela, só o número. */
  ratio?: number;
  /** O que a métrica mede, em palavras de quem não conhece o nome. */
  meaning?: ReactNode;
  /** Pontos fixos da escala. São âncoras para ler o número, não faixas de "bom" ou "ruim". */
  references?: readonly MetricReference[];
  /** A conta que deu o número, com o que entrou nela. */
  calculation?: ReactNode;
  /** O que o número não prova. */
  limits?: ReactNode;
  /** A variação contra uma medição comparável, com a regra dita no próprio texto. */
  change?: MetricChange;
  /** Um selo curto de classificação, só quando existe uma regra para ele. */
  badge?: ReactNode;
}

/**
 * Uma métrica com o que a pessoa precisa para interpretá-la: o número, onde ele cai na escala, o que significa neste
 * caso e, sob demanda, o que a métrica mede e o que ela não garante. Nada aqui inventa uma faixa: a classificação vem
 * pronta de quem conhece a regra.
 */
export function MetricInsight({
  label,
  value,
  reading,
  ratio,
  meaning,
  references,
  calculation,
  limits,
  change,
  badge
}: MetricInsightProps) {
  const hasDetails = Boolean(meaning) || Boolean(references?.length) || Boolean(calculation) || Boolean(limits);
  return (
    <li className={styles.item}>
      <div className={styles.head}>
        <h5 className={styles.label}>{label}</h5>
        {badge ? <span className={styles.badge}>{badge}</span> : null}
      </div>
      <p className={styles.value}>{value}</p>
      {ratio === undefined ? null : <RatioMeter value={ratio} label={label} valueText={value} />}
      <p className={styles.reading}>{reading}</p>
      {change ? (
        <p className={styles.change}>
          <StatusLabel tone={change.tone}>{change.text}</StatusLabel>
        </p>
      ) : null}
      {hasDetails ? (
        <Disclosure summary="Como ler">
          <div className={styles.details}>
            {meaning ? <p>{meaning}</p> : null}
            {references?.length ? (
              <dl className={styles.references} aria-label={`Escala de ${label}`}>
                {references.map((reference) => (
                  <div key={reference.at}>
                    <dt>{reference.at}</dt>
                    <dd>{reference.text}</dd>
                  </div>
                ))}
              </dl>
            ) : null}
            {calculation ? <p>{calculation}</p> : null}
            {limits ? <p className={styles.limits}>{limits}</p> : null}
          </div>
        </Disclosure>
      ) : null}
    </li>
  );
}
