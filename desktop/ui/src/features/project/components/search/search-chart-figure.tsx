import type { ReactNode } from 'react';

import styles from './search.module.scss';

/** A figura de um gráfico: o resumo em texto vai no rótulo, para quem não vê o desenho ouvir os mesmos números. */
export function Figure({ summary, children }: { summary: string; children: ReactNode }) {
  return (
    <figure className={styles.chart} aria-label={summary}>
      {children}
    </figure>
  );
}
