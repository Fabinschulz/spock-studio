import type { KeyboardEvent, Ref } from 'react';

import type { ContextDelivery } from '@/shared/schema';

import type { DeliveryDay } from '../../domain/delivery-summary';
import { DeliveryRow } from './delivery-row';
import styles from './delivery-list.module.scss';

interface DeliveryListProps {
  days: readonly DeliveryDay[];
  selectedId: string | null;
  onSelect: (delivery: ContextDelivery) => void;
  /** ↑ e ↓ passam da entrega em foco (`fromId`) para a vizinha: `-1` a anterior, `1` a próxima. */
  onStep: (fromId: string, direction: -1 | 1) => void;
  ref?: Ref<HTMLDivElement>;
}

/** A linha do tempo: as entregas agrupadas por dia, da mais nova para a mais antiga. */
export function DeliveryList({ days, selectedId, onSelect, onStep, ref }: DeliveryListProps) {
  const step = (event: KeyboardEvent) => {
    if (event.key !== 'ArrowDown' && event.key !== 'ArrowUp') return;
    const from = (event.target as HTMLElement).closest<HTMLElement>('[data-delivery-id]')?.dataset.deliveryId;
    if (!from) return;
    event.preventDefault();
    onStep(from, event.key === 'ArrowDown' ? 1 : -1);
  };

  return (
    // eslint-disable-next-line jsx-a11y/no-static-element-interactions -- o teclado só encurta o caminho entre as linhas, que já são botões.
    <div ref={ref} className={styles.list} onKeyDown={step}>
      {days.map((day) => (
        <section key={day.key} className={styles.day} aria-label={`Entregas de ${day.label}`}>
          <h3 className={styles.dayTitle}>
            {day.label} <span className={styles.count}>{day.items.length}</span>
          </h3>
          <ul className={styles.items}>
            {day.items.map((delivery) => (
              <DeliveryRow
                key={delivery.id}
                delivery={delivery}
                selected={delivery.id === selectedId}
                onSelect={onSelect}
              />
            ))}
          </ul>
        </section>
      ))}
    </div>
  );
}
