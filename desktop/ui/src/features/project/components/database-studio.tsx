import type { EngineClient } from '@/shared/api';
import { errorMessage } from '@/shared/api';
import {
  EmptyState,
  ErrorState,
  FilterChip,
  FilterChipRow,
  FilterToolbar,
  InlineNotice,
  LoadingState,
  StatusChip,
  SurfaceCard
} from '@/shared/components';
import { runningOn, useAction } from '@/shared/hooks';
import type { DatabaseOverview, DatabaseQueryResult, DatabaseSchemaResult, DatabaseView } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useCallback, useEffect, useState } from 'react';

import { formatDatabasesMeta } from '../domain/catalog-filter';
import { checkDatabase, queryDatabase, readDatabases, readDatabaseSchema } from '../service/database-api';
import { DatabaseSection } from './database-section';
import styles from './database-studio.module.scss';

type StudioPanel = 'query' | 'diagram' | 'config';

export function DatabaseStudio({ client, projectId }: { client: EngineClient; projectId: string }) {
  const load = useCallback(() => readDatabases(client, projectId), [client, projectId]);
  const [overview, setOverview] = useState<DatabaseOverview | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [panel, setPanel] = useState<StudioPanel>('query');
  const [sql, setSql] = useState('SELECT 1');
  const [queryResult, setQueryResult] = useState<DatabaseQueryResult | null>(null);
  const [queryError, setQueryError] = useState<string | null>(null);
  const [queryBusy, setQueryBusy] = useState(false);
  const [schema, setSchema] = useState<DatabaseSchemaResult | null>(null);
  const [schemaError, setSchemaError] = useState<string | null>(null);
  const [schemaBusy, setSchemaBusy] = useState(false);

  const reload = useCallback(async () => {
    setLoading(true);
    setLoadError(null);
    try {
      const next = await load();
      setOverview(next);
    } catch (cause) {
      setOverview(null);
      setLoadError(errorMessage(cause, 'Não foi possível ler os bancos deste projeto.'));
    } finally {
      setLoading(false);
    }
  }, [load]);

  useEffect(() => {
    void reload();
  }, [reload]);

  const { busy, error, running, run } = useAction(() => void reload());

  const databases = overview?.databases ?? [];
  const selected =
    databases.find((item) => item.id === selectedId) ??
    databases.find((item) => item.configured) ??
    databases[0] ??
    null;
  const activeId = selected?.id ?? null;

  const runQuery = async () => {
    if (!activeId) return;
    setQueryBusy(true);
    setQueryError(null);
    try {
      setQueryResult(await queryDatabase(client, projectId, activeId, sql));
    } catch (cause) {
      setQueryResult(null);
      setQueryError(errorMessage(cause, 'Não foi possível executar a consulta.'));
    } finally {
      setQueryBusy(false);
    }
  };

  const loadSchema = useCallback(async () => {
    if (!activeId) return;
    setSchemaBusy(true);
    setSchemaError(null);
    try {
      setSchema(await readDatabaseSchema(client, projectId, activeId));
    } catch (cause) {
      setSchema(null);
      setSchemaError(errorMessage(cause, 'Não foi possível ler o esquema.'));
    } finally {
      setSchemaBusy(false);
    }
  }, [activeId, client, projectId]);

  useEffect(() => {
    if (panel === 'diagram' && selected?.configured) void loadSchema();
  }, [panel, selected?.configured, selected?.id, loadSchema]);

  if (loading && !overview) return <LoadingState>Lendo os bancos do projeto…</LoadingState>;

  if (loadError && !overview) return <ErrorState onRetry={() => void reload()}>{loadError}</ErrorState>;

  if (!overview) return null;

  return (
    <div className={styles.shell}>
      <aside className={styles.explorer} aria-label="Bancos do projeto">
        <p className={styles.explorerMeta}>{formatDatabasesMeta(databases.length)}</p>
        {databases.length === 0 ? (
          <EmptyState title="Nenhum banco">Abra Configurar para cadastrar um banco de leitura.</EmptyState>
        ) : (
          <ul className={styles.explorerList}>
            {databases.map((database) => (
              <li key={database.id}>
                <button
                  type="button"
                  className={styles.explorerItem}
                  data-selected={database.id === activeId || undefined}
                  onClick={() => {
                    setSelectedId(database.id);
                    setQueryResult(null);
                    setSchema(null);
                  }}
                >
                  <span className={styles.explorerTitle}>{database.id}</span>
                  <span className={styles.explorerSub}>{database.engine}</span>
                  <StatusChip tone={database.configured ? 'success' : 'warning'}>
                    {database.configured ? 'Pronto' : 'Incompleto'}
                  </StatusChip>
                </button>
              </li>
            ))}
          </ul>
        )}
      </aside>

      <div className={styles.workspace}>
        <FilterToolbar>
          <FilterChipRow aria-label="Área de trabalho">
            <FilterChip label="Consulta" selected={panel === 'query'} onClick={() => setPanel('query')} />
            <FilterChip label="Diagrama" selected={panel === 'diagram'} onClick={() => setPanel('diagram')} />
            <FilterChip label="Configurar" selected={panel === 'config'} onClick={() => setPanel('config')} />
          </FilterChipRow>
        </FilterToolbar>

        {panel === 'config' ? (
          <DatabaseSection client={client} projectId={projectId} sharedOverview={overview} onSharedReload={() => void reload()} />
        ) : null}

        {panel === 'query' ? (
          <WorkspaceQuery
            selected={selected}
            sql={sql}
            onSql={setSql}
            queryBusy={queryBusy}
            queryError={queryError}
            queryResult={queryResult}
            checkBusy={busy}
            checkError={error}
            runningCheck={runningOn(running, selected?.id ?? '')}
            onRun={() => void runQuery()}
            onCheck={() =>
              selected &&
              void run(() => checkDatabase(client, projectId, selected.id), 'Não foi possível testar.', {
                name: 'check',
                target: selected.id,
                success: (checked) => checked.message
              })
            }
          />
        ) : null}

        {panel === 'diagram' ? (
          <WorkspaceDiagram
            selected={selected}
            schema={schema}
            schemaError={schemaError}
            schemaBusy={schemaBusy}
            onRefresh={() => void loadSchema()}
          />
        ) : null}
      </div>
    </div>
  );
}

function WorkspaceQuery({
  selected,
  sql,
  onSql,
  queryBusy,
  queryError,
  queryResult,
  checkBusy,
  checkError,
  runningCheck,
  onRun,
  onCheck
}: {
  selected: DatabaseView | null;
  sql: string;
  onSql: (value: string) => void;
  queryBusy: boolean;
  queryError: string | null;
  queryResult: DatabaseQueryResult | null;
  checkBusy: boolean;
  checkError: string | null;
  runningCheck: string | null;
  onRun: () => void;
  onCheck: () => void;
}) {
  if (!selected) return <EmptyState>Escolha um banco na lista ao lado.</EmptyState>;

  return (
    <div className={styles.panel}>
      {!selected.configured ? (
        <InlineNotice tone="warning">
          Este banco ainda não está pronto. No SQLite, crie o arquivo; na rede, salve a senha em Configurar.
        </InlineNotice>
      ) : null}
      <label className={styles.sqlLabel}>
        SQL (somente leitura)
        <textarea className={styles.sqlInput} value={sql} rows={6} spellCheck={false} onChange={(event) => onSql(event.target.value)} />
      </label>
      <div className={styles.toolbar}>
        <Button type="button" variant="contained" disabled={queryBusy || !selected.configured} onClick={onRun}>
          {queryBusy ? 'Executando…' : 'Executar'}
        </Button>
        <Button type="button" variant="outlined" disabled={checkBusy || !selected} onClick={onCheck}>
          {runningCheck === 'check' ? 'Testando…' : 'Testar conexão'}
        </Button>
      </div>
      {queryError ? <InlineNotice tone="danger">{queryError}</InlineNotice> : null}
      {checkError ? <InlineNotice tone="danger">{checkError}</InlineNotice> : null}
      {queryResult ? <QueryTable result={queryResult} /> : null}
    </div>
  );
}

function QueryTable({ result }: { result: DatabaseQueryResult }) {
  return (
    <>
      <p className={styles.queryMeta} aria-live="polite">
        {result.rowCount} linha{result.rowCount === 1 ? '' : 's'}
        {result.truncated ? ' (limite atingido)' : ''}
      </p>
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
                  <td key={cellIndex}>{cell === null ? '—' : String(cell)}</td>
                ))}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </>
  );
}

function WorkspaceDiagram({
  selected,
  schema,
  schemaError,
  schemaBusy,
  onRefresh
}: {
  selected: DatabaseView | null;
  schema: DatabaseSchemaResult | null;
  schemaError: string | null;
  schemaBusy: boolean;
  onRefresh: () => void;
}) {
  if (!selected) return <EmptyState>Escolha um banco na lista ao lado.</EmptyState>;
  if (!selected.configured) {
    return (
      <InlineNotice tone="warning">Complete a configuração deste banco para gerar o diagrama.</InlineNotice>
    );
  }

  const tables = schema?.tables ?? [];

  return (
    <div className={styles.panel}>
      <div className={styles.toolbar}>
        <Button type="button" variant="contained" disabled={schemaBusy} onClick={onRefresh}>
          {schemaBusy ? 'Lendo esquema…' : 'Atualizar diagrama'}
        </Button>
      </div>
      {schemaError ? <InlineNotice tone="danger">{schemaError}</InlineNotice> : null}
      {tables.length === 0 && !schemaBusy ? <EmptyState>Nenhuma tabela encontrada neste banco.</EmptyState> : null}
      {tables.length > 0 ? (
        <div className={styles.erGrid}>
          {tables.map((table) => (
            <SurfaceCard key={table.name} tone="flush" className={styles.erTable}>
              <p className={styles.erTableName}>{table.name}</p>
              <ul className={styles.erColumns}>
                {table.columns.map((column) => (
                  <li key={column.name}>
                    <span className={styles.erColName}>{column.name}</span>
                    <span className={styles.erColType}>{column.type}</span>
                    {column.primaryKey ? <span className={styles.erPk}>PK</span> : null}
                  </li>
                ))}
              </ul>
            </SurfaceCard>
          ))}
        </div>
      ) : null}
      {schema && schema.relations.length > 0 ? (
        <section className={styles.relations} aria-label="Relacionamentos">
          <h3>Relacionamentos</h3>
          <ul>
            {schema.relations.map((relation) => (
              <li key={`${relation.fromTable}.${relation.fromColumn}-${relation.toTable}.${relation.toColumn}`}>
                {relation.fromTable}.{relation.fromColumn} → {relation.toTable}.{relation.toColumn}
              </li>
            ))}
          </ul>
        </section>
      ) : null}
    </div>
  );
}