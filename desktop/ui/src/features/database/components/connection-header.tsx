import { ConfirmAction, MetricGrid, MetricItem } from '@/shared/components';
import type { DatabaseCheck, DatabaseView } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useState } from 'react';

import { describeTarget, engineLabel, isNetwork } from '../domain/connection-form';
import styles from './connection-header.module.scss';

interface ConnectionHeaderProps {
  database: DatabaseView;
  /** O último "visto agora" desta tela; nulo enquanto ninguém conferiu. */
  check: DatabaseCheck | undefined;
  busy: boolean;
  checking: boolean;
  removing: boolean;
  onCheck: () => void;
  onEdit: () => void;
  onRemove: () => void;
}

/** Quem é a conexão aberta, em que estado está e o que dá para fazer com ela. */
export function ConnectionHeader({
  database,
  check,
  busy,
  checking,
  removing,
  onCheck,
  onEdit,
  onRemove
}: ConnectionHeaderProps) {
  const [confirming, setConfirming] = useState(false);
  const network = isNetwork(database.engine);
  const target = describeTarget(database);
  const canCheck = network ? database.local !== null : database.path !== null;

  return (
    <section className={styles.header} aria-label={`Conexão ${database.id}`}>
      <div className={styles.top}>
        <div className={styles.titles}>
          <h2 className={styles.name}>{database.id}</h2>
          <span className={styles.engine}>{engineLabel(database.engine)}</span>
          {target ? (
            <span className={styles.target} title={target}>
              {target}
            </span>
          ) : null}
        </div>
        <div className={styles.actions}>
          {canCheck ? (
            <Button type="button" variant="outlined" size="small" disabled={busy} onClick={onCheck}>
              {checking ? 'Conferindo…' : network ? 'Testar conexão' : 'Conferir arquivo'}
            </Button>
          ) : null}
          {network || database.savedHere ? (
            <Button type="button" variant="outlined" size="small" disabled={busy} onClick={onEdit}>
              {database.savedHere ? 'Editar' : 'Configurar aqui'}
            </Button>
          ) : null}
          {database.savedHere ? (
            <Button type="button" variant="outlined" size="small" disabled={busy} onClick={() => setConfirming(true)}>
              Remover
            </Button>
          ) : null}
        </div>
      </div>

      <MetricGrid aria-label="Estado da conexão" density="compact" className={styles.badges}>
        <MetricItem
          label="Projeto"
          value={database.declared ? 'Declarado no projeto' : 'Falta declarar no projeto'}
          tone={database.declared ? 'success' : 'warning'}
        />
        {network ? (
          <MetricItem
            label="Cofre"
            value={database.passwordStored ? 'Senha no cofre' : 'Sem senha neste computador'}
            tone={database.passwordStored ? 'success' : 'warning'}
          />
        ) : null}
        {database.fileExists === false ? (
          <MetricItem label="Arquivo" value="Arquivo não encontrado" tone="warning" />
        ) : null}
        <MetricItem
          label="Máquina"
          value={database.configured ? 'Configurado aqui' : 'Não configurado aqui'}
          tone={database.configured ? 'success' : 'neutral'}
        />
        {check ? (
          <MetricItem
            label="Teste"
            value={check.reachable ? 'Respondeu agora' : 'Não respondeu agora'}
            tone={check.reachable ? 'success' : 'danger'}
          />
        ) : null}
      </MetricGrid>
      {check?.message ? (
        <p className={styles.check} role="status">
          {check.message}
        </p>
      ) : null}

      {confirming ? (
        <ConfirmAction
          label={`Remover o banco ${database.id}`}
          confirmLabel="Remover deste computador"
          cancelLabel="Manter"
          busy={removing}
          onConfirm={() => {
            setConfirming(false);
            onRemove();
          }}
          onCancel={() => setConfirming(false)}
        >
          Isto apaga o que o Spock guarda neste computador (endereço, usuário e senha, ou o caminho do SQLite). A
          declaração no spock.yaml continua até um plano retirá-la.
        </ConfirmAction>
      ) : null}
    </section>
  );
}
