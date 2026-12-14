import { CLOUD_STATUS } from '@/features/cloud';
import { EmptyState, ProviderLogo, StatusChip } from '@/shared/components';
import { pathTo } from '@/shared/routing';
import type { CloudConnection } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';

import styles from '../infrastructure-page.module.scss';

/** As contas cloud que a infraestrutura enxerga, com a marca de cada provedor e o estado da conexão. */
export function CloudProviders({ connections }: { connections: readonly CloudConnection[] | null }) {
  return (
    <div className={styles.panel}>
      {connections === null ? (
        <p className={styles.hint}>Não foi possível ler as conexões cloud.</p>
      ) : connections.length === 0 ? (
        <EmptyState
          title="Nenhuma conexão cloud cadastrada"
          action={
            <Button type="button" variant="outlined" size="small" href={pathTo('cloud')}>
              Abrir Conexões › Nuvem
            </Button>
          }
        >
          Cadastre uma conta para a infraestrutura enxergar provedores e regiões.
        </EmptyState>
      ) : (
        <ul className={styles.tools} aria-label="Conexões cloud">
          {connections.map((connection) => {
            const status = CLOUD_STATUS[connection.status];
            return (
              <li key={connection.id} className={styles.tool}>
                <div className={styles.toolRow}>
                  <ProviderLogo provider={connection.provider} size="sm" />
                  <span className={styles.toolTitles}>
                    <span className={styles.rowTitle}>{connection.name}</span>
                  </span>
                  <StatusChip tone={status.tone}>{status.label}</StatusChip>
                </div>
              </li>
            );
          })}
        </ul>
      )}
      {connections && connections.length > 0 ? (
        <div className={styles.actions}>
          <p className={styles.hint}>
            As conexões leem contas e recursos; o OpenTofu (ou o Terraform) declara e muda a infraestrutura.
          </p>
          <Button type="button" variant="outlined" size="small" href={pathTo('cloud')}>
            Abrir Conexões › Nuvem
          </Button>
        </div>
      ) : null}
    </div>
  );
}
