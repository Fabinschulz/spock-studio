import { StatusChip, type Tone } from '@/shared/components';
import type { ContextDelivery, ContextDeliveryOmission } from '@/shared/schema';

import { pieceInfo } from '../domain/context-labels';
import { codeFromReason, omissionLabel, summarizeOmissionCodes } from '../domain/omission-codes';
import styles from './context-selection-summary.module.scss';

type SelectionEntry = ContextDelivery['selection'][number];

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

function entryDetail(entry: SelectionEntry, hasOmittedCodes: boolean): string | undefined {
  if (entry.state === 'used') {
    const count = `${entry.itemCount ?? 0} item(ns)`;
    // Com a lista de códigos abaixo, a contagem "de fora" na peça vira só ruído.
    if (hasOmittedCodes || !(entry.omittedCount ?? 0)) return count;
    return `${count}, ${entry.omittedCount} de fora`;
  }

  if (!entry.reason) return undefined;
  const code = codeFromReason(entry.reason);
  return code ? omissionLabel(code) : entry.reason;
}

/**
 * Peças da política de contexto (used/skipped/empty): a mesma telemetria do MCP e do registro de entrega, em chips.
 * Quando há `omitted` com código estável, a tela mostra o motivo (orçamento, fonte fechada, …), não só a contagem.
 */
export function ContextSelectionSummary({
  selection,
  omitted = [],
  label = 'Como o Spock amplificou o contexto',
  explainPieces = false
}: {
  selection: readonly SelectionEntry[];
  omitted?: readonly ContextDeliveryOmission[];
  label?: string;
  /** Diz, ao lado da peça, o que o nome técnico (Léxico, Brain, Estrutural) quer dizer. */
  explainPieces?: boolean;
}) {
  if (selection.length === 0 && omitted.length === 0) return null;

  const codes = summarizeOmissionCodes(omitted);

  return (
    <section className={styles.wrap} aria-label={label}>
      <p className={styles.title}>{label}</p>
      {selection.length > 0 ? (
        <ul className={styles.list}>
          {selection.map((entry) => {
            const info = pieceInfo(entry.piece);
            const piece = info.label;
            const state = STATE_LABEL[entry.state] ?? entry.state;
            const tone = STATE_TONE[entry.state] ?? 'neutral';
            const detail = [explainPieces ? info.plain : null, entryDetail(entry, codes !== null)]
              .filter(Boolean)
              .join(' · ');
            return (
              <li key={`${entry.piece}-${entry.state}`} className={styles.item}>
                <StatusChip tone={tone}>
                  {piece}: {state}
                </StatusChip>
                {detail ? <span className={styles.detail}>{detail}</span> : null}
              </li>
            );
          })}
        </ul>
      ) : null}
      {codes ? (
        <p className={styles.omitted}>
          {omitted.length} {omitted.length === 1 ? 'item ficou' : 'itens ficaram'} de fora: {codes}
        </p>
      ) : null}
    </section>
  );
}
