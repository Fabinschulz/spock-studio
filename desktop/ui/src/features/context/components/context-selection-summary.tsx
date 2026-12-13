import { StatusChip, type Tone } from '@/shared/components';
import type { ContextDelivery } from '@/shared/schema';

import styles from './context-selection-summary.module.scss';

type SelectionEntry = ContextDelivery['selection'][number];

const PIECE_LABEL: Record<string, string> = {
  identity: 'Identidade',
  harness: 'Harness',
  connectors: 'Conectores',
  lexical: 'Léxico',
  brain: 'Brain',
  structural: 'Estrutural',
  decisions: 'Decisões',
  management: 'Gestão',
  infrastructure: 'Infraestrutura',
  delivery: 'Entrega'
};

const STATE_LABEL: Record<string, string> = {
  used: 'usou',
  skipped: 'pulou',
  empty: 'vazio',
  not_applicable: 'não se aplica'
};

const STATE_TONE: Record<string, Tone> = {
  used: 'success',
  skipped: 'warning',
  empty: 'neutral',
  not_applicable: 'neutral'
};

/**
 * Peças da política de contexto (used/skipped/empty): a mesma telemetria do MCP e do registro de entrega, em chips.
 */
export function ContextSelectionSummary({
  selection,
  label = 'Como o Spock amplificou o contexto'
}: {
  selection: readonly SelectionEntry[];
  label?: string;
}) {
  if (selection.length === 0) return null;

  return (
    <section className={styles.wrap} aria-label={label}>
      <p className={styles.title}>{label}</p>
      <ul className={styles.list}>
        {selection.map((entry) => {
          const piece = PIECE_LABEL[entry.piece] ?? entry.piece;
          const state = STATE_LABEL[entry.state] ?? entry.state;
          const tone = STATE_TONE[entry.state] ?? 'neutral';
          const counts =
            entry.state === 'used'
              ? `${entry.itemCount ?? 0} item(ns)${(entry.omittedCount ?? 0) > 0 ? `, ${entry.omittedCount} de fora` : ''}`
              : entry.reason
                ? entry.reason
                : undefined;
          return (
            <li key={`${entry.piece}-${entry.state}`} className={styles.item}>
              <StatusChip tone={tone}>
                {piece}: {state}
              </StatusChip>
              {counts ? <span className={styles.detail}>{counts}</span> : null}
            </li>
          );
        })}
      </ul>
    </section>
  );
}
