import { InlineNotice, LoadingState, TabStrip, tabId, tabPanelId } from '@/shared/components';
import { useCopyToClipboard } from '@/shared/hooks';
import type { DatabaseQueryResult, DatabaseSchemaResult, DatabaseView } from '@/shared/schema';
import { Button, PlayIcon } from '@mariliz/ui-kit';
import { useState } from 'react';

import { notReady } from '../domain/database-readiness';
import { resultToCsv } from '../domain/database-sql';
import type { SavedQuery } from '../domain/saved-queries';
import type { useQuerySession } from '../hooks/use-query-session';
import { QueryLibrary } from './query-library';
import styles from './query-panel.module.scss';
import { ResultGrid } from './result-grid';
import { SqlEditor } from './sql-editor';

const STRIP_ID = 'banco-saida';

interface QueryPanelProps {
  database: DatabaseView;
  /** As tabelas e colunas que o editor oferece ao autocompletar; nulo enquanto o esquema não chegou. */
  schema: DatabaseSchemaResult | null;
  session: ReturnType<typeof useQuerySession>;
  saved: readonly SavedQuery[];
  onSave: (name: string, sql: string) => void;
  onRemoveSaved: (name: string) => void;
  /** Um banco incompleto leva a quem o completa. */
  onConfigure: () => void;
}

/** Escrever, executar e ler o resultado (ou o plano) da consulta, com as salvas e as recentes ao lado. */
export function QueryPanel({ database, schema, session, saved, onSave, onRemoveSaved, onConfigure }: QueryPanelProps) {
  const [libraryOpen, setLibraryOpen] = useState(false);
  const { sql, setSql, result, error, busy, plan, planError, planBusy, history, output, setOutput, run, explain } =
    session;
  const pending = notReady(database);
  const ready = pending === null;
  const canRun = ready && !busy;

  return (
    <div className={styles.panel}>
      <div className={styles.work}>
        {pending ? (
          <InlineNotice tone="warning" title="Este banco ainda não está pronto">
            {pending.reason}
            {pending.fixableHere ? (
              <>
                {' '}
                <Button type="button" variant="text" size="small" onClick={onConfigure}>
                  Completar a configuração
                </Button>
              </>
            ) : null}
          </InlineNotice>
        ) : null}

        <SqlEditor
          value={sql}
          onChange={setSql}
          onRun={() => void run()}
          engine={database.engine}
          schema={schema}
          disabled={!ready}
        />

        <div className={styles.toolbar}>
          <Button
            type="button"
            variant="contained"
            startIcon={<PlayIcon fontSize="small" aria-hidden="true" />}
            disabled={!canRun}
            onClick={() => void run()}
          >
            {busy ? 'Executando…' : 'Executar'}
          </Button>
          <Button
            type="button"
            variant="outlined"
            disabled={!ready || planBusy}
            title="Mostra como o banco executaria a consulta, sem executá-la"
            onClick={() => void explain()}
          >
            {planBusy ? 'Gerando plano…' : 'Ver plano'}
          </Button>
          <Button
            type="button"
            variant="text"
            aria-pressed={libraryOpen}
            onClick={() => setLibraryOpen((open) => !open)}
          >
            Salvas e recentes
          </Button>
          <span className={styles.hint}>Ctrl + Enter executa</span>
        </div>

        <section className={styles.results} aria-label="Resultado e plano">
          <TabStrip
            id={STRIP_ID}
            aria-label="Saída da consulta"
            value={output}
            onChange={setOutput}
            tabs={[
              { id: 'result', label: 'Resultado', badge: result ? result.rowCount : undefined },
              { id: 'plan', label: 'Plano de execução' }
            ]}
            trailing={output === 'result' && result ? <CopyCsv result={result} /> : null}
          />
          <div
            role="tabpanel"
            id={tabPanelId(STRIP_ID, output)}
            aria-labelledby={tabId(STRIP_ID, output)}
            className={styles.output}
          >
            {output === 'result' ? (
              <ResultView busy={busy} error={error} result={result} />
            ) : (
              <PlanView busy={planBusy} error={planError} plan={plan} />
            )}
          </div>
        </section>
      </div>

      {libraryOpen ? (
        <aside className={styles.library} aria-label="Consultas salvas e recentes">
          <QueryLibrary
            saved={saved}
            history={history}
            sql={sql}
            onLoad={setSql}
            onSave={onSave}
            onRemove={onRemoveSaved}
          />
        </aside>
      ) : null}
    </div>
  );
}

function ResultView({
  busy,
  error,
  result
}: {
  busy: boolean;
  error: string | null;
  result: DatabaseQueryResult | null;
}) {
  if (busy) return <LoadingState>Executando a consulta…</LoadingState>;
  if (error) return <InlineNotice tone="danger">{error}</InlineNotice>;
  if (!result) {
    return (
      <p className={styles.idle}>
        Execute a consulta com Ctrl + Enter, ou abra uma tabela na lista para ver as primeiras linhas.
      </p>
    );
  }
  return (
    <>
      <p className={styles.meta} aria-live="polite">
        {result.rowCount} linha{result.rowCount === 1 ? '' : 's'}
        {result.truncated ? ' (limite atingido)' : ''}
      </p>
      <ResultGrid result={result} label="Resultado da consulta" />
    </>
  );
}

function PlanView({ busy, error, plan }: { busy: boolean; error: string | null; plan: DatabaseQueryResult | null }) {
  if (busy) return <LoadingState>Gerando o plano de execução…</LoadingState>;
  if (error) return <InlineNotice tone="danger">{error}</InlineNotice>;
  if (!plan) {
    return <p className={styles.idle}>Use “Ver plano” para ver como o banco executaria a consulta, sem executá-la.</p>;
  }
  return <ResultGrid result={plan} label="Plano de execução" />;
}

function CopyCsv({ result }: { result: DatabaseQueryResult }) {
  const { state, copy } = useCopyToClipboard({ resetAfterMs: 2500 });
  return (
    <Button type="button" variant="text" size="small" onClick={() => void copy(resultToCsv(result))}>
      {state === 'copied' ? 'CSV copiado' : state === 'failed' ? 'Não foi possível copiar' : 'Copiar como CSV'}
    </Button>
  );
}
