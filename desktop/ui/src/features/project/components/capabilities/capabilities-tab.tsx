import { PageSection, StatusChip } from '@/shared/components';
import type { Discovery } from '@/shared/schema';

import { INVENTORY_ROWS, capabilityTotals } from '../../domain/overview-summary';
import styles from './capabilities-tab.module.scss';

/**
 * O inventário dos seis tipos, item a item: o que as ferramentas de IA já encontram no projeto, se o Spock o gerencia, onde
 * está o arquivo e o problema que a leitura achou nele. Os seis tipos ficam à vista: o zero também informa.
 */
export function CapabilitiesTab({ discovery }: { discovery: Discovery }) {
  const { managed, total } = capabilityTotals(discovery);

  return (
    <PageSection
      variant="panel"
      title="O que já existe no projeto"
      description={
        total === 0
          ? 'Nenhum assistente, instrução ou checagem foi encontrado nos seis tipos.'
          : `${managed} de ${total} gerenciadas pelo Spock. As outras são do projeto: o Spock as lê, mas não as altera.`
      }
    >
      <div className={styles.groups}>
        {INVENTORY_ROWS.map(([label, key, hint]) => {
          const items = discovery.inventory[key];
          return (
            <section key={key} className={styles.group} aria-label={label}>
              <div className={styles.head}>
                <h3 className={styles.title}>{label}</h3>
                <span className={styles.hint}>
                  {hint} · {items.length === 0 ? 'nenhum' : items.length}
                </span>
              </div>
              {items.length === 0 ? (
                <p className={styles.none}>Nada neste tipo.</p>
              ) : (
                <ul className={styles.items} aria-label={`${label}: itens`}>
                  {items.map((item) => (
                    <li key={`${item.path}:${item.name}`} className={styles.item}>
                      <span className={styles.name}>{item.name}</span>
                      <StatusChip tone={item.managed ? 'success' : 'warning'}>
                        {item.managed ? 'Gerenciado' : 'Não gerenciado'}
                      </StatusChip>
                      <span className={styles.path}>{item.path}</span>
                      {item.issue ? <span className={styles.issue}>{item.issue}</span> : null}
                    </li>
                  ))}
                </ul>
              )}
            </section>
          );
        })}
      </div>
    </PageSection>
  );
}
