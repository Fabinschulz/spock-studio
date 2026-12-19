import { PageSection, StatusChip } from '@/shared/components';
import type { Discovery } from '@/shared/schema';

import { INVENTORY_ROWS } from '../../domain/overview-summary';
import styles from './inventory-section.module.scss';

/** O que as ferramentas de IA já encontram no projeto, por tipo. Os seis tipos ficam à vista: o zero também informa. */
export function InventorySection({ discovery }: { discovery: Discovery }) {
  return (
    <PageSection
      variant="panel"
      title="O que já existe"
      description="Assistentes, instruções e checagens que as ferramentas de IA encontram neste projeto."
    >
      <ul className={styles.grid} aria-label="O que já existe">
        {INVENTORY_ROWS.map(([label, key, hint]) => {
          const items = discovery.inventory[key];
          const unmanaged = items.some((item) => !item.managed);
          const names = items.map((item) => item.name).join(', ');
          return (
            <li key={key} className={styles.item}>
              <div className={styles.head}>
                <h3 className={styles.title}>{label}</h3>
                <StatusChip tone={items.length === 0 ? 'neutral' : unmanaged ? 'warning' : 'success'}>
                  {items.length > 0 ? items.length : 'nenhum'}
                  {unmanaged ? ' · não gerenciado' : ''}
                </StatusChip>
              </div>
              <p className={styles.hint}>{hint}</p>
              {items.length > 0 ? (
                <p className={styles.names} title={names}>
                  {names}
                </p>
              ) : (
                <p className={styles.none}>Nada neste tipo.</p>
              )}
            </li>
          );
        })}
      </ul>
    </PageSection>
  );
}
