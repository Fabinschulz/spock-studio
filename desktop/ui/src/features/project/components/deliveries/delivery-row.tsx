import { intentLabel } from '@/features/context';
import { StatusChip } from '@/shared/components';
import type { ContextDelivery } from '@/shared/schema';
import { cn } from '@/shared/utils';

import { toolWithVia } from '../../domain/delivery-labels';
import { budgetRatio, omittedCount, piecesUsed, timeOfDay } from '../../domain/delivery-summary';
import { BudgetBar } from './budget-bar';
import styles from './delivery-row.module.scss';

interface DeliveryRowProps {
  delivery: ContextDelivery;
  selected: boolean;
  onSelect: (delivery: ContextDelivery) => void;
}

/**
 * Uma entrega numa linha curta: hora, ferramenta, intenção, orçamento e o que ficou de fora. Em lista larga cabe numa linha só;
 * com o painel aberto, os indicadores descem para uma segunda linha. O resto vive no painel de detalhe.
 */
export function DeliveryRow({ delivery, selected, onSelect }: DeliveryRowProps) {
  const outside = omittedCount(delivery);
  const pieces = piecesUsed(delivery);
  const budget = `${delivery.usedTokens} de ${delivery.budgetTokens} tokens`;

  return (
    <li>
      <button
        type="button"
        className={cn(styles.row, selected && styles.selected)}
        data-delivery-id={delivery.id}
        aria-current={selected ? 'true' : undefined}
        onClick={() => onSelect(delivery)}
      >
        <span className={styles.main}>
          <span className={styles.when}>{timeOfDay(delivery.deliveredAt)}</span>
          <span className={styles.tool}>{toolWithVia(delivery)}</span>
          <span className={styles.intent}>{intentLabel(delivery.intent)}</span>
        </span>
        <span className={styles.indicators}>
          <span className={styles.budget}>
            <BudgetBar ratio={budgetRatio(delivery)} label="Orçamento de tokens usado" text={budget} decorative />
            <span>{budget}</span>
          </span>
          {pieces.total > 0 ? (
            <span>
              {pieces.used} de {pieces.total} peças usadas
            </span>
          ) : null}
          {outside > 0 ? <span>{outside === 1 ? '1 item fora' : `${outside} itens fora`}</span> : null}
          {delivery.reused ? <StatusChip tone="neutral">Reaproveitado</StatusChip> : null}
        </span>
      </button>
    </li>
  );
}
