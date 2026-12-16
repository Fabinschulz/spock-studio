import { explainEntry, type HubEntry, type useConnectionsHub } from '@/features/connections-hub';
import { InlineNotice, LoadingState, StatusChip } from '@/shared/components';
import { paths } from '@/shared/routing';
import type { UsageProfile } from '@/shared/usage-profile';
import { Button } from '@mariliz/ui-kit';
import { Link, useNavigate } from 'react-router';

import { groupConnections } from '../domain/connection-order';
import styles from '../onboarding.module.scss';

type Hub = ReturnType<typeof useConnectionsHub>;

function EntryRow({ entry, hub }: { entry: HubEntry; hub: Hub }) {
  const navigate = useNavigate();
  const explanation = explainEntry(entry);
  return (
    <li className={styles.connection}>
      <div className={styles.connectionHead}>
        <span className={styles.connectionName}>{entry.name}</span>
        <StatusChip tone={entry.tone}>{entry.statusLabel}</StatusChip>
      </div>
      {explanation ? (
        <p className={styles.muted}>
          {explanation.happened} {explanation.todo}
        </p>
      ) : null}
      <div className={styles.actions}>
        {entry.recheck ? (
          <Button
            type="button"
            size="small"
            variant="outlined"
            disabled={hub.busy}
            onClick={() => void hub.recheck(entry)}
          >
            {hub.checking === entry.id ? 'Testando…' : 'Testar'}
          </Button>
        ) : null}
        <Button type="button" size="small" variant="text" onClick={() => void navigate(entry.manageTo)}>
          {entry.health === 'available' ? 'Conectar' : 'Gerenciar'}
        </Button>
      </div>
    </li>
  );
}

/** As conexões que importam ao perfil, com o estado que o motor dá; conectada e válida não pede nada de novo. */
export function ConnectionsStep({ hub, profile }: { hub: Hub; profile: UsageProfile | null }) {
  if (!hub.hub.settled) return <LoadingState>Lendo as conexões…</LoadingState>;
  if (hub.hub.value === null)
    return (
      <InlineNotice tone="warning">
        Não foi possível ler as conexões agora. Dá para seguir e conectar depois em Conexões.
      </InlineNotice>
    );

  const { relevant, others } = groupConnections(hub.entries, profile);
  return (
    <>
      <ul
        className={styles.list}
        aria-label={profile && profile.connections.length > 0 ? 'Conexões do seu perfil' : 'Conexões'}
      >
        {relevant.map((entry) => (
          <EntryRow key={entry.id} entry={entry} hub={hub} />
        ))}
      </ul>
      {others.length > 0 ? (
        <ul className={styles.list} aria-label="Outras conexões suas">
          {others.map((entry) => (
            <EntryRow key={entry.id} entry={entry} hub={hub} />
          ))}
        </ul>
      ) : null}
      {hub.unavailable.length > 0 ? (
        <InlineNotice tone="warning">
          Parte das conexões não respondeu agora; a lista pode estar incompleta.
        </InlineNotice>
      ) : null}
      {hub.message ? <InlineNotice tone="warning">{hub.message}</InlineNotice> : null}
      <p className={styles.muted}>
        Nenhuma é obrigatória. Todas as conexões, com permissões e vínculos, ficam em{' '}
        <Link to={paths.connections}>Conexões</Link>.
      </p>
    </>
  );
}
