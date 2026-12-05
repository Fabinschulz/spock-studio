import type { EngineClient } from '@/shared/api';
import { errorMessage } from '@/shared/api';
import { ErrorState, FilterChip, FilterChipRow, FilterToolbar, LoadingState } from '@/shared/components';
import { runningOn, useAction, useAsyncResource } from '@/shared/hooks';
import type { DatabaseOverview, DatabaseQueryResult, DatabaseSchemaResult } from '@/shared/schema';
import { useCallback, useState } from 'react';

import { previewSql, rememberQuery } from '../domain/database-sql';
import { useSavedQueries } from '../hooks/use-saved-queries';
import {
  checkDatabase,
  explainDatabase,
  queryDatabase,
  readDatabases,
  readDatabaseSchema
} from '../service/database-api';
import { DatabaseDiagramPanel } from './database-diagram-panel';
import { DatabaseExplorer } from './database-explorer';
import { DatabaseQueryPanel } from './database-query-panel';
import { DatabaseSection } from './database-section';
import { DatabaseStructurePanel } from './database-structure-panel';
import styles from './database-studio.module.scss';

type StudioPanel = 'query' | 'structure' | 'diagram' | 'config';

export function DatabaseStudio({ client, projectId }: { client: EngineClient; projectId: string }) {
  const load = useCallback(() => readDatabases(client, projectId), [client, projectId]);
  const overviewResource = useAsyncResource<DatabaseOverview>(load, { keepPrevious: true });
  const { reload } = overviewResource;
  const overview = overviewResource.status === 'ready' ? overviewResource.value : null;
  const loadError =
    overviewResource.status === 'error'
      ? errorMessage(overviewResource.error, 'Não foi possível ler os bancos deste projeto.')
      : null;
  const loading = overviewResource.status === 'loading';
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [panel, setPanel] = useState<StudioPanel>('query');
  const [sql, setSql] = useState('SELECT 1');
  const [queryResult, setQueryResult] = useState<DatabaseQueryResult | null>(null);
  const [queryError, setQueryError] = useState<string | null>(null);
  const [queryBusy, setQueryBusy] = useState(false);
  const [history, setHistory] = useState<string[]>([]);
  const [activeTable, setActiveTable] = useState<string | null>(null);
  const [plan, setPlan] = useState<DatabaseQueryResult | null>(null);
  const [planError, setPlanError] = useState<string | null>(null);
  const [planBusy, setPlanBusy] = useState(false);
  const savedQueries = useSavedQueries(projectId);

  const { busy, error, running, run } = useAction(() => reload());

  const databases = overview?.databases ?? [];
  const selected =
    databases.find((item) => item.id === selectedId) ??
    databases.find((item) => item.configured) ??
    databases[0] ??
    null;
  const activeId = selected?.id ?? null;

  const runQuery = async (text = sql) => {
    if (!activeId) return;
    setQueryBusy(true);
    setQueryError(null);
    try {
      setQueryResult(await queryDatabase(client, projectId, activeId, text));
      setHistory((current) => rememberQuery(current, text));
    } catch (cause) {
      setQueryResult(null);
      setQueryError(errorMessage(cause, 'Não foi possível executar a consulta.'));
    } finally {
      setQueryBusy(false);
    }
  };

  const explainQuery = async () => {
    if (!activeId) return;
    setPlanBusy(true);
    setPlanError(null);
    try {
      setPlan(await explainDatabase(client, projectId, activeId, sql));
    } catch (cause) {
      setPlan(null);
      setPlanError(errorMessage(cause, 'Não foi possível obter o plano de execução.'));
    } finally {
      setPlanBusy(false);
    }
  };

  // O esquema alimenta o explorador e o diagrama: é lido com o banco pronto, fora da aba de configuração.
  const configured = selected?.configured ?? false;
  const loadSchema = useCallback(
    () =>
      panel !== 'config' && configured && activeId
        ? readDatabaseSchema(client, projectId, activeId)
        : Promise.resolve<DatabaseSchemaResult | null>(null),
    [panel, configured, activeId, client, projectId]
  );
  const schemaResource = useAsyncResource<DatabaseSchemaResult | null>(loadSchema, { keepPrevious: true });
  const schema = schemaResource.status === 'ready' ? schemaResource.value : null;
  const schemaBusy = schemaResource.status === 'loading';
  const schemaError =
    schemaResource.status === 'error' ? errorMessage(schemaResource.error, 'Não foi possível ler o esquema.') : null;

  if (loading && !overview) return <LoadingState>Lendo os bancos do projeto…</LoadingState>;

  if (loadError && !overview) return <ErrorState onRetry={() => reload()}>{loadError}</ErrorState>;

  if (!overview) return null;

  const openTable = (table: string) => {
    if (!selected) return;
    const text = previewSql(selected.engine, table);
    setActiveTable(table);
    setSql(text);
    setPanel('query');
    void runQuery(text);
  };

  return (
    <div className={styles.shell}>
      <DatabaseExplorer
        databases={databases}
        activeId={activeId}
        onSelect={(id) => {
          setSelectedId(id);
          setQueryResult(null);
          setPlan(null);
          setPlanError(null);
          setActiveTable(null);
        }}
        schema={schema}
        schemaBusy={schemaBusy}
        schemaError={schemaError}
        activeTable={activeTable}
        onOpenTable={openTable}
      />

      <div className={styles.workspace}>
        <FilterToolbar>
          <FilterChipRow aria-label="Área de trabalho">
            <FilterChip label="Consulta" selected={panel === 'query'} onClick={() => setPanel('query')} />
            <FilterChip label="Estrutura" selected={panel === 'structure'} onClick={() => setPanel('structure')} />
            <FilterChip label="Diagrama" selected={panel === 'diagram'} onClick={() => setPanel('diagram')} />
            <FilterChip label="Configurar" selected={panel === 'config'} onClick={() => setPanel('config')} />
          </FilterChipRow>
        </FilterToolbar>

        {panel === 'config' ? (
          <DatabaseSection
            client={client}
            projectId={projectId}
            sharedOverview={overview}
            onSharedReload={() => void reload()}
          />
        ) : null}

        {panel === 'query' ? (
          <DatabaseQueryPanel
            selected={selected}
            onConfigure={() => setPanel('config')}
            sql={sql}
            onSql={setSql}
            history={history}
            queryBusy={queryBusy}
            queryError={queryError}
            queryResult={queryResult}
            checkBusy={busy}
            checkError={error}
            runningCheck={runningOn(running, selected?.id ?? '')}
            onRun={() => void runQuery()}
            plan={plan}
            planError={planError}
            planBusy={planBusy}
            onExplain={() => void explainQuery()}
            saved={savedQueries.saved}
            onSave={savedQueries.save}
            onRemoveSaved={savedQueries.remove}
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

        {panel === 'structure' ? (
          <DatabaseStructurePanel
            selected={selected}
            onConfigure={() => setPanel('config')}
            schema={schema}
            schemaBusy={schemaBusy}
            onOpenTable={openTable}
          />
        ) : null}

        {panel === 'diagram' ? (
          <DatabaseDiagramPanel
            selected={selected}
            onConfigure={() => setPanel('config')}
            schema={schema}
            schemaError={schemaError}
            schemaBusy={schemaBusy}
            onRefresh={() => schemaResource.reload()}
          />
        ) : null}
      </div>
    </div>
  );
}
