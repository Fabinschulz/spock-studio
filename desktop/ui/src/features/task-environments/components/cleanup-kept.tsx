import type { CleanupPlan } from '@/shared/schema';
import { Disclosure } from '@/shared/components';

import { plural } from '@/shared/utils';
import { cloneLabel, idleText } from '../domain/environment-cleanup';
import styles from './environment-cleanup.module.scss';

/** O que passou da idade mas fica, com o motivo que o motor deu: é o que impede de apagar trabalho que ainda não está no servidor. */
export function CleanupKept({ plan }: { plan: CleanupPlan }) {
  const count = plan.workspacesKept.length + plan.clonesKept.length;
  if (count === 0) return null;

  return (
    <Disclosure summary={`Ficam como estão: ${plural(count, 'item', 'itens')}`}>
      <ul role="list" className={styles.keptList} aria-label="Itens que ficam e o motivo">
        {plan.workspacesKept.map((item) => (
          <li key={`workspace:${item.workspaceId}`}>
            <KeptRow title={item.branch} idle={idleText(item.idleDays)} reasons={item.reasons} />
          </li>
        ))}
        {plan.clonesKept.map((item) => (
          <li key={`clone:${item.cloneId}`}>
            <KeptRow title={cloneLabel(item.repository)} idle={null} reasons={item.reasons} />
          </li>
        ))}
      </ul>
    </Disclosure>
  );
}

function KeptRow({ title, idle, reasons }: { title: string; idle: string | null; reasons: readonly string[] }) {
  return (
    <>
      <p className={styles.keptTitle}>
        {title}
        {idle ? <span className={styles.hint}> ({idle})</span> : null}
      </p>
      {reasons.length > 0 ? (
        <ul role="list" className={styles.reasons}>
          {reasons.map((reason) => (
            <li key={reason}>{reason}</li>
          ))}
        </ul>
      ) : null}
    </>
  );
}
