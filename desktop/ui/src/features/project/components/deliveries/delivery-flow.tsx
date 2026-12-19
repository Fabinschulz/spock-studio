import type { ContextDelivery } from '@/shared/schema';
import { cn } from '@/shared/utils';

import { toolWithVia } from '../../domain/delivery-labels';
import { originGroups, pieceRows } from '../../domain/delivery-detail';
import { count } from '../../domain/knowledge-text';
import styles from './delivery-flow.module.scss';

const GLYPH = { used: '✓', skipped: '◌', empty: '○', other: '·' } as const;

/**
 * O caminho de uma entrega em três passos: de onde veio o que entrou, o que o Spock escolheu e a quem chegou. Montado só com
 * as fontes e as peças que a entrega registra; o que o registro não traz (entregas antigas) é dito, nunca preenchido.
 */
export function DeliveryFlow({ delivery }: { delivery: ContextDelivery }) {
  const origins = originGroups(delivery.sources);
  const pieces = pieceRows(delivery.selection);

  return (
    <div className={styles.frame}>
      <ol className={styles.flow} aria-label="Fluxo da entrega">
        <li className={styles.step}>
          <h4 className={styles.stepTitle}>Origem</h4>
          {origins.length === 0 ? (
            <p className={styles.muted}>Este registro não lista as fontes.</p>
          ) : (
            <ul className={styles.list}>
              {origins.map((origin) => (
                <li key={origin.section} className={styles.entry}>
                  <span>{origin.label}</span>
                  <span className={styles.number}>{origin.count}</span>
                </li>
              ))}
            </ul>
          )}
        </li>
        <li className={styles.arrow} aria-hidden="true" />

        <li className={styles.step}>
          <h4 className={styles.stepTitle}>O Spock seleciona</h4>
          {pieces.length === 0 ? (
            <p className={styles.muted}>Este registro não traz as peças avaliadas.</p>
          ) : (
            <ul className={styles.list}>
              {pieces.map((piece) => (
                <li key={piece.piece} className={styles.piece}>
                  <span className={cn(styles.glyph, styles[piece.state])} aria-hidden="true">
                    {GLYPH[piece.state]}
                  </span>
                  <span className={styles.pieceText}>
                    <span>
                      {piece.label}: {piece.stateLabel}
                      {piece.detail ? ` · ${piece.detail}` : ''}
                    </span>
                    {piece.plain ? <span className={styles.muted}>{piece.plain}</span> : null}
                  </span>
                </li>
              ))}
            </ul>
          )}
        </li>
        <li className={styles.arrow} aria-hidden="true" />

        <li className={styles.step}>
          <h4 className={styles.stepTitle}>Destino</h4>
          <p className={styles.destination}>{toolWithVia(delivery)}</p>
          <p className={styles.muted}>
            Recebeu {count(delivery.sources.length, 'item', 'itens')}, {delivery.usedTokens} de {delivery.budgetTokens}{' '}
            tokens.
          </p>
        </li>
      </ol>
    </div>
  );
}
