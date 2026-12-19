import { AppIcon, StatusBadge } from '@/shared/components';
import type { McpServer } from '@/shared/schema';
import { cn } from '@/shared/utils';

import type { ReactNode } from 'react';

import { envBreakdown, transportInfo, type McpReach } from '../../domain/mcp-summary';
import styles from './mcp.module.scss';

const REACH_ICON: Record<McpReach, ReactNode> = {
  local: <AppIcon name="terminal" size="inherit" />,
  remote: <AppIcon name="remote" size="inherit" />,
  unknown: <AppIcon name="service" size="inherit" />
};

/** Só o que o `.mcp.json` declara: nome, o que roda, de onde vêm as variáveis e onde há credencial escrita. Nunca valores. */
export function McpServerCard({ server }: { server: McpServer }) {
  const transport = transportInfo(server.transport);
  const exposed = server.literalSecrets.length > 0;

  return (
    <li className={cn(styles.card, exposed && styles.attention)}>
      <div className={styles.head}>
        <span className={styles.icon} aria-hidden="true">
          {REACH_ICON[transport.reach]}
        </span>
        <div className={styles.titles}>
          <h3 className={styles.name}>{server.name}</h3>
          <span className={styles.kind}>{transport.label}</span>
        </div>
        {exposed ? (
          <span className={styles.state}>
            <StatusBadge tone="warning" icon={<AppIcon name="security" size="inherit" />}>
              Credencial escrita no arquivo
            </StatusBadge>
          </span>
        ) : null}
      </div>

      <p className={styles.command}>
        <span className={styles.commandLabel}>{transport.runs}</span>{' '}
        <code className={styles.commandValue}>{server.runs || 'não informado'}</code>
      </p>

      {server.env.length > 0 ? (
        <div className={styles.section}>
          <p className={styles.sectionTitle}>{envBreakdown(server)}</p>
          <ul className={styles.list} aria-label={`Variáveis de ${server.name}`}>
            {server.env.map((variable) => (
              <li key={variable.name} className={styles.listItem}>
                <span className={styles.mono}>{variable.name}</span>
                <span className={variable.referenced ? styles.itemNote : styles.warning}>
                  {variable.referenced ? 'vem do ambiente' : 'valor escrito no arquivo'}
                </span>
              </li>
            ))}
          </ul>
        </div>
      ) : null}

      {exposed ? (
        <div className={styles.section}>
          <ul className={cn(styles.list, styles.warning)} aria-label={`Credenciais escritas em ${server.name}`}>
            {server.literalSecrets.map((secret) => (
              <li key={secret.where} className={styles.listItem}>
                <span className={styles.mono}>{secret.where}</span>
                <span>{secret.why}</span>
              </li>
            ))}
          </ul>
          <p className={styles.fix}>
            Troque o valor por uma referência ao ambiente, como <span className={styles.mono}>${'{NOME}'}</span>, e
            revogue a credencial atual: ela já esteve escrita num arquivo do projeto.
          </p>
        </div>
      ) : null}
    </li>
  );
}
