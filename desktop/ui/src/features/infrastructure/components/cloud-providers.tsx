import { CLOUD_STATUS } from '@/features/cloud';
import { ProviderLogo, StatusLabel } from '@/shared/components';
import { pathTo } from '@/shared/routing';
import type { CloudConnection } from '@/shared/schema';
import { Link } from 'react-router';

import styles from '../infrastructure-page.module.scss';

/** As contas cloud que a infraestrutura enxerga, com a marca de cada provedor e o estado da conexão. */
export function CloudProviders({ connections }: { connections: readonly CloudConnection[] | null }) {
  return (
    <div className={styles.panel}>
      {connections === null ? (
        <p className={styles.hint}>Não foi possível ler as conexões cloud.</p>
      ) : connections.length === 0 ? (
        <p className={styles.hint}>Nenhuma conexão cloud cadastrada.</p>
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
                  <StatusLabel tone={status.tone}>{status.label}</StatusLabel>
                </div>
              </li>
            );
          })}
        </ul>
      )}
      <p className={styles.hint}>
        As conexões leem contas e recursos; o OpenTofu (ou o Terraform) declara e muda a infraestrutura.{' '}
        <Link to={pathTo('cloud')}>Abrir Conexões › Nuvem</Link>
      </p>
    </div>
  );
}
