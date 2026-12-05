import { InlineNotice } from '@/shared/components';
import { useCopyToClipboard } from '@/shared/hooks';
import type { DatabaseQueryResult, DatabaseView } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import type { KeyboardEvent } from 'react';

import { resultToCsv } from '../domain/database-sql';
import type { SavedQuery } from '../domain/saved-queries';
import { NoDatabase } from './no-database';
import { SavedQueries } from './saved-queries';
import styles from './database-studio.module.scss';

interface DatabaseQueryPanelProps {
  selected: DatabaseView | null;
  /** Sem banco nenhum, o painel leva a quem cadastra. */
  onConfigure: () => void;
  sql: string;
  onSql: (value: string) => void;
  history: readonly string[];
  queryBusy: boolean;
  queryError: string | null;
  queryResult: DatabaseQueryResult | null;
  checkBusy: boolean;
  checkError: string | null;
  runningCheck: string | null;
  onRun: () => void;
  onCheck: () => void;
  plan: DatabaseQueryResult | null;
  planError: string | null;
  planBusy: boolean;
  onExplain: () => void;
  saved: readonly SavedQuery[];
  onSave: (name: string, sql: string) => void;
  onRemoveSaved: (name: string) => void;
}

export function DatabaseQueryPanel({
  selected,
  onConfigure,
  sql,
  onSql,
  history,
  queryBusy,
  queryError,
  queryResult,
  checkBusy,
  checkError,
  runningCheck,
  onRun,
  onCheck,
  plan,
  planError,
  planBusy,
  onExplain,
  saved,
  onSave,
  onRemoveSaved
}: DatabaseQueryPanelProps) {
  if (!selected) return <NoDatabase onConfigure={onConfigure} />;

  const canRun = selected.configured && !queryBusy;
  // Ctrl/⌘ + Enter executa, como em qualquer cliente de SQL.
  const onKeyDown = (event: KeyboardEvent<HTMLTextAreaElement>) => {
    if (event.key === 'Enter' && (event.ctrlKey || event.metaKey) && canRun) {
      event.preventDefault();
      onRun();
    }
  };

  return (
    <div className={styles.panel}>
      {!selected.configured ? (
        <InlineNotice tone="warning">
          Este banco ainda não está pronto. No SQLite, crie o arquivo; na rede, salve a senha em Configurar.
        </InlineNotice>
      ) : null}
      <label className={styles.sqlLabel}>
        SQL (somente leitura)
        <textarea
          className={styles.sqlInput}
          value={sql}
          rows={6}
          spellCheck={false}
          onChange={(event) => onSql(event.target.value)}
          onKeyDown={onKeyDown}
        />
      </label>
      <div className={styles.toolbar}>
        <Button type="button" variant="contained" disabled={!canRun} onClick={onRun}>
          {queryBusy ? 'Executando…' : 'Executar'}
        </Button>
        <Button
          type="button"
          variant="outlined"
          disabled={!canRun || planBusy}
          title="Mostra como o banco executaria a consulta, sem executá-la"
          onClick={onExplain}
        >
          {planBusy ? 'Gerando plano…' : 'Ver plano'}
        </Button>
        <Button type="button" variant="outlined" disabled={checkBusy} onClick={onCheck}>
          {runningCheck === 'check' ? 'Testando…' : 'Testar conexão'}
        </Button>
        <span className={styles.hint}>Ctrl + Enter executa</span>
      </div>
      <SavedQueries saved={saved} sql={sql} onLoad={onSql} onSave={onSave} onRemove={onRemoveSaved} />
      {history.length > 0 ? (
        <details className={styles.history}>
          <summary>Consultas recentes ({history.length})</summary>
          <ul>
            {history.map((entry) => (
              <li key={entry}>
                <button
                  type="button"
                  className={styles.historyItem}
                  title="Voltar para o editor"
                  onClick={() => onSql(entry)}
                >
                  {entry}
                </button>
              </li>
            ))}
          </ul>
        </details>
      ) : null}
      {queryError ? <InlineNotice tone="danger">{queryError}</InlineNotice> : null}
      {checkError ? <InlineNotice tone="danger">{checkError}</InlineNotice> : null}
      {planError ? <InlineNotice tone="danger">{planError}</InlineNotice> : null}
      {plan ? (
        <section className={styles.plan} aria-label="Plano de execução">
          <h3>Plano de execução</h3>
          <ResultGrid result={plan} />
        </section>
      ) : null}
      {queryResult ? <QueryTable result={queryResult} /> : null}
    </div>
  );
}

function QueryTable({ result }: { result: DatabaseQueryResult }) {
  const { state, copy } = useCopyToClipboard({ resetAfterMs: 2500 });

  return (
    <>
      <div className={styles.resultBar}>
        <p className={styles.queryMeta} aria-live="polite">
          {result.rowCount} linha{result.rowCount === 1 ? '' : 's'}
          {result.truncated ? ' (limite atingido)' : ''}
        </p>
        <Button type="button" variant="text" size="small" onClick={() => void copy(resultToCsv(result))}>
          {state === 'copied' ? 'CSV copiado' : state === 'failed' ? 'Não foi possível copiar' : 'Copiar como CSV'}
        </Button>
      </div>
      <ResultGrid result={result} />
    </>
  );
}

function ResultGrid({ result }: { result: DatabaseQueryResult }) {
  return (
    <div className={styles.resultTable}>
      <table>
        <thead>
          <tr>
            {result.columns.map((column) => (
              <th key={column}>{column}</th>
            ))}
          </tr>
        </thead>
        <tbody>
          {result.rows.map((row, index) => (
            <tr key={index}>
              {row.map((cell, cellIndex) => (
                <td key={cellIndex}>{cell === null ? <span className={styles.nullCell}>nulo</span> : String(cell)}</td>
              ))}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
