import { EmptyState } from '@/shared/components';

import styles from './deliveries-empty.module.scss';

/** As colunas que cada entrega vai ter, em silhueta: a pessoa vê o que vai aparecer quando uma IDE ou o fluxo pedir contexto. */
const PREVIEW = ['Ferramenta', 'Tokens usados', 'Peças usadas'] as const;

export function DeliveriesEmpty() {
  return (
    <>
      <EmptyState>
        Nenhum pacote de contexto foi entregue a este projeto ainda. Quando uma IDE ou o fluxo de engenharia pedir, ele
        aparece aqui.
      </EmptyState>
      <ul className={styles.preview} aria-hidden="true">
        {[0, 1, 2].map((row) => (
          <li key={row} className={styles.row}>
            {PREVIEW.map((label) => (
              <span key={label} className={styles.cell}>
                <span className={styles.label}>{label}</span>
                <span className={styles.bar} />
              </span>
            ))}
          </li>
        ))}
      </ul>
    </>
  );
}
