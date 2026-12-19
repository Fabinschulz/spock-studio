import type { SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { errorMessage } from '@/shared/api';
import {
  AppIcon,
  ErrorState,
  LoadingState,
  PROJECT_WORKSPACE_PANEL,
  tabId,
  tabPanelId,
  TabStrip,
  Workspace,
  WorkspaceStatusLine
} from '@/shared/components';
import { useAsyncResource } from '@/shared/hooks';
import { pathTo } from '@/shared/routing';
import type { DatabaseOverview, DatabaseSchemaResult } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useCallback, useState } from 'react';
import { useNavigate } from 'react-router';

import { MAX_DECLARED_DATABASES } from '../domain/connection-form';
import { previewSql } from '../domain/database-sql';
import { connectionsStatusText } from '../domain/workspace-status';
import { useConnectionForm } from '../hooks/use-connection-form';
import { useDatabaseActions } from '../hooks/use-database-actions';
import { useQuerySession } from '../hooks/use-query-session';
import { useSavedQueries } from '../hooks/use-saved-queries';
import { readDatabases, readDatabaseSchema } from '../service/database-api';
import { ConnectionDrawer, type SubmitMode } from './connection/connection-drawer';
import { ConnectionExplorer } from './schema/connection-explorer';
import { ConnectionHeader } from './connection/connection-header';
import { ConnectionNotices } from './connection/connection-notices';
import styles from './database-workspace.module.scss';
import { DiagramPanel } from './schema/diagram-panel';
import { EmptyWorkspace } from './empty-workspace';
import { IdeConnectionPanel } from './connection/ide-connection-panel';
import { QueryPanel } from './query/query-panel';
import { SchemaGate } from './schema/schema-gate';
import { StructurePanel } from './schema/structure-panel';

type StudioTab = 'query' | 'structure' | 'diagram' | 'ide';

const TABS = [
  { id: 'query', label: 'Consulta' },
  { id: 'structure', label: 'Estrutura' },
  { id: 'diagram', label: 'Diagrama' }
] as const satisfies readonly { id: StudioTab; label: string }[];

// Só existe com bancos declarados no projeto: sem declaração não há o que ligar à IDE.
const IDE_TAB = { id: 'ide', label: 'IDEs' } as const satisfies { id: StudioTab; label: string };

const STRIP_ID = 'banco';

/**
 * O módulo de banco de dados: a lista de conexões e tabelas ao lado, a conexão aberta no centro (consulta, estrutura,
 * diagrama) e o cadastro num painel lateral. Aqui só se liga o estado; cada parte cuida do que mostra.
 */
export function DatabaseWorkspace({ client, project }: { client: EngineClient; project: SelectedProject }) {
  const { projectId } = project;
  const navigate = useNavigate();
  const load = useCallback(() => readDatabases(client, projectId), [client, projectId]);
  const overviewResource = useAsyncResource<DatabaseOverview>(load, { keepPrevious: true });
  const { reload } = overviewResource;
  const overview = overviewResource.status === 'ready' ? overviewResource.value : null;

  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [tab, setTab] = useState<StudioTab>('query');
  const [activeTable, setActiveTable] = useState<string | null>(null);
  const [drawerOpen, setDrawerOpen] = useState(false);
  // O erro do motor só é do painel quando foi ele que o provocou: um erro velho de outra ação não deve abri-lo.
  const [saveFailed, setSaveFailed] = useState(false);
  // O banco que acabou de ser salvo e testado pelo painel: o resultado só vale enquanto os campos seguem como foram salvos.
  const [testedId, setTestedId] = useState<string | null>(null);

  const databases = overview?.databases ?? [];
  const selected =
    databases.find((item) => item.id === selectedId) ??
    databases.find((item) => item.configured) ??
    databases[0] ??
    null;
  const activeId = selected?.id ?? null;
  const configured = selected?.configured ?? false;

  const session = useQuerySession(client, projectId, activeId);
  const savedQueries = useSavedQueries(projectId);
  const connection = useConnectionForm();
  const actions = useDatabaseActions(client, projectId, overview, reload);

  // O esquema alimenta a lista de tabelas, a estrutura e o diagrama: é lido com o banco pronto, uma vez por banco.
  const loadSchema = useCallback(
    () =>
      configured && activeId
        ? readDatabaseSchema(client, projectId, activeId)
        : Promise.resolve<DatabaseSchemaResult | null>(null),
    [configured, activeId, client, projectId]
  );
  const schemaResource = useAsyncResource<DatabaseSchemaResult | null>(loadSchema, { keepPrevious: true });
  const schema = schemaResource.status === 'ready' ? schemaResource.value : null;
  const schemaBusy = schemaResource.status === 'loading';
  const schemaError =
    schemaResource.status === 'error' ? errorMessage(schemaResource.error, 'Não foi possível ler o esquema.') : null;

  const canCreate = overview !== null && overview.stableId !== null && databases.length < MAX_DECLARED_DATABASES;

  const select = (id: string) => {
    setSelectedId(id);
    setActiveTable(null);
    session.reset();
  };

  const openCreate = () => {
    connection.begin(null);
    setSaveFailed(false);
    setTestedId(null);
    setDrawerOpen(true);
  };

  const openEdit = () => {
    if (!selected) return;
    connection.begin(selected);
    setSaveFailed(false);
    setTestedId(null);
    setDrawerOpen(true);
  };

  const closeDrawer = () => {
    setDrawerOpen(false);
    connection.clear();
  };

  const submit = async (mode: SubmitMode) => {
    const input = connection.submit();
    if (!input) return;
    if (!(await actions.save(input))) {
      setSaveFailed(true);
      return;
    }
    // Quem acabou de salvar vê o banco: abre o recém-criado, ou relê o que foi editado.
    setSelectedId(input.id);
    setActiveTable(null);
    session.reset();
    schemaResource.reload();
    if (mode === 'save') {
      closeDrawer();
      return;
    }
    // O painel fica aberto com o resultado: quem testa quer saber se deu certo, e corrigir ali mesmo se não deu.
    setTestedId(input.id);
    await actions.check(input.id);
    schemaResource.reload();
  };

  const changeForm = (patch: Partial<typeof connection.form>) => {
    setTestedId(null);
    connection.update(patch);
  };

  const remove = async () => {
    if (!selected) return;
    if (await actions.remove(selected.id)) {
      setSelectedId(null);
      setActiveTable(null);
      session.reset();
    }
  };

  const openTable = (table: string) => {
    if (!selected) return;
    const text = previewSql(selected.engine, table);
    setActiveTable(table);
    session.setSql(text);
    setTab('query');
    void session.run(text);
  };

  const workspaceProps = {
    title: 'Banco de dados',
    panelKey: PROJECT_WORKSPACE_PANEL,
    meta: project.displayName,
    sidebarLabel: 'Conexões'
  } as const;

  if (!overview) {
    return (
      <Workspace
        {...workspaceProps}
        status={<WorkspaceStatusLine state={overviewResource.status === 'error' ? 'error' : 'loading'} />}
      >
        <div className={styles.state}>
          {overviewResource.status === 'error' ? (
            <ErrorState onRetry={reload}>
              {errorMessage(overviewResource.error, 'Não foi possível ler os bancos deste projeto.')}
            </ErrorState>
          ) : (
            <LoadingState>Lendo os bancos do projeto…</LoadingState>
          )}
        </div>
      </Workspace>
    );
  }

  const ide = overview.ide ?? null;
  const tabs = ide ? [...TABS, IDE_TAB] : TABS;
  // A aba some quando a declaração some (o último banco declarado foi retirado): volta para a consulta.
  const activeTab = tab === 'ide' && !ide ? 'query' : tab;

  const notices = (
    <ConnectionNotices
      overview={overview}
      // Com o painel aberto o erro aparece nele, junto do que a pessoa digitou.
      error={drawerOpen ? null : actions.error}
      notice={actions.notice?.text ?? null}
      warnings={actions.warnings}
      needsPlan={actions.needsPlan}
    />
  );

  return (
    <Workspace
      {...workspaceProps}
      status={<WorkspaceStatusLine state="ready">{connectionsStatusText(databases.length)}</WorkspaceStatusLine>}
      actions={
        overview.stableId !== null ? (
          <Button
            type="button"
            variant="contained"
            startIcon={<AppIcon name="add" />}
            disabled={!canCreate}
            onClick={openCreate}
          >
            Novo banco
          </Button>
        ) : (
          <Button type="button" variant="contained" onClick={() => void navigate(pathTo('configure'))}>
            Configurar projeto
          </Button>
        )
      }
      sidebar={
        <ConnectionExplorer
          databases={databases}
          activeId={activeId}
          onSelect={select}
          schema={schema}
          schemaBusy={schemaBusy}
          schemaError={schemaError}
          activeTable={activeTable}
          onOpenTable={openTable}
          projectReady={overview.stableId !== null}
        />
      }
    >
      {selected ? (
        <ConnectionHeader
          key={selected.id}
          database={selected}
          check={drawerOpen ? undefined : actions.checks[selected.id]}
          busy={actions.busy}
          checking={actions.runningOn(selected.id) === 'check'}
          removing={actions.runningOn(selected.id) === 'remove'}
          onCheck={() => void actions.check(selected.id)}
          onEdit={openEdit}
          onRemove={() => void remove()}
        />
      ) : null}
      {/* Os avisos não saem do lugar quando o último banco é removido: o do resultado da remoção continua à vista. */}
      {notices}
      {selected ? (
        <>
          <TabStrip
            id={STRIP_ID}
            aria-label="Área de trabalho"
            className={styles.tabs}
            tabs={tabs}
            value={activeTab}
            onChange={setTab}
          />
          <div
            role="tabpanel"
            id={tabPanelId(STRIP_ID, activeTab)}
            aria-labelledby={tabId(STRIP_ID, activeTab)}
            className={styles.panel}
          >
            {activeTab === 'query' ? (
              <QueryPanel
                database={selected}
                schema={schema}
                session={session}
                saved={savedQueries.saved}
                onSave={savedQueries.save}
                onRemoveSaved={savedQueries.remove}
                onConfigure={openEdit}
              />
            ) : activeTab === 'ide' && ide ? (
              <IdeConnectionPanel ide={ide} databases={databases} />
            ) : (
              <SchemaGate
                database={selected}
                schema={schema}
                busy={schemaBusy}
                error={schemaError}
                onRetry={schemaResource.reload}
                onConfigure={openEdit}
              >
                {(ready) =>
                  activeTab === 'structure' ? (
                    <StructurePanel schema={ready} onOpenTable={openTable} />
                  ) : (
                    <DiagramPanel
                      schema={ready}
                      busy={schemaBusy}
                      error={schemaError}
                      onRefresh={schemaResource.reload}
                    />
                  )
                }
              </SchemaGate>
            )}
          </div>
        </>
      ) : (
        <EmptyWorkspace onCreate={openCreate} canCreate={canCreate} projectReady={overview.stableId !== null} />
      )}

      <ConnectionDrawer
        open={drawerOpen}
        overview={overview}
        form={connection.form}
        errors={connection.errors}
        editing={connection.editing}
        saving={actions.runningSave}
        testing={testedId !== null && actions.runningOn(testedId) === 'check'}
        check={testedId !== null ? (actions.checks[testedId] ?? null) : null}
        error={saveFailed || testedId !== null ? actions.error : null}
        onChange={changeForm}
        onTouch={connection.touch}
        onSubmit={(mode) => void submit(mode)}
        onClose={closeDrawer}
      />
    </Workspace>
  );
}
