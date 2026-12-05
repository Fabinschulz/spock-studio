import type { EngineClient } from '@/shared/api';
import {
  ConfirmAction,
  Disclosure,
  EmptyState,
  InlineNotice,
  PageSection,
  ResourceView,
  StatusChip,
  SurfaceCard
} from '@/shared/components';
import { runningOn, useAction, useAsyncResource } from '@/shared/hooks';
import { paths } from '@/shared/routing/paths';
import type { DatabaseOverview, DatabaseView } from '@/shared/schema';
import { Button, Checkbox, SelectField, TextField } from '@mariliz/ui-kit';
import { useCallback, useState, type FormEvent } from 'react';
import { Link } from 'react-router';

import { formatDatabasesMeta } from '../domain/catalog-filter';
import styles from '../project-page.module.scss';
import {
  checkDatabase,
  readDatabases,
  removeDatabase,
  saveDatabase,
  type DatabaseInput
} from '../service/database-api';
import rowStyles from './database-row.module.scss';

const ENGINES: readonly { label: string; value: string; port?: number }[] = [
  { label: 'PostgreSQL', value: 'postgres', port: 5432 },
  { label: 'MySQL', value: 'mysql', port: 3306 },
  { label: 'MariaDB', value: 'mariadb', port: 3306 },
  { label: 'SQL Server', value: 'sqlserver', port: 1433 },
  { label: 'SQLite', value: 'sqlite' }
];

const SQLITE = 'sqlite';

const MAX_ROWS_CEILING = 1000;

interface FormState {
  id: string;
  engine: string;
  host: string;
  port: string;
  database: string;
  user: string;
  password: string;
  path: string;
  ssl: boolean;
  maxRows: string;
}

const EMPTY: FormState = {
  id: '',
  engine: 'postgres',
  host: '',
  port: '',
  database: '',
  user: '',
  password: '',
  path: '',
  ssl: false,
  maxRows: ''
};

function engineLabel(engine: string): string {
  return ENGINES.find((item) => item.value === engine)?.label ?? engine;
}

/** Vazio vale "usar o padrão"; um número fora do intervalo é erro de quem digitou, não um valor a corrigir calado. */
function parseNumber(text: string, min: number, max: number): number | null | 'invalid' {
  const trimmed = text.trim();
  if (trimmed === '') return null;
  const value = Number(trimmed);
  return Number.isInteger(value) && value >= min && value <= max ? value : 'invalid';
}

function formFrom(database: DatabaseView): FormState {
  return {
    id: database.id,
    engine: database.engine,
    host: database.local?.host ?? '',
    port: database.local?.port?.toString() ?? '',
    database: database.local?.database ?? '',
    user: database.local?.user ?? '',
    password: '',
    path: database.path ?? '',
    ssl: database.ssl,
    maxRows: database.maxRows?.toString() ?? ''
  };
}

/**
 * A senha vai do campo ao motor e dele ao cofre do sistema. Nada disso é gravado no projeto, no Git ou em arquivo, e a
 * tela nunca recebe a senha de volta.
 */
function DatabaseSafetyNotes() {
  return (
    <Disclosure summary="Como o Spock trata o banco">
      <ul className={styles.plainList} aria-label="Como o Spock trata o banco">
        <li>
          A senha vai para o cofre do sistema. Ela não é gravada no projeto, no Git nem em arquivo, e o Spock não a
          mostra de volta.
        </li>
        <li>
          O endereço, o banco e o usuário ficam na pasta de dados do Spock. O projeto recebe só a declaração do banco,
          sem nenhuma credencial.
        </li>
        <li>
          O SQLite é um arquivo dentro do projeto: não tem senha nem passa pelo cofre. O Spock só guarda o caminho dele.
        </li>
        <li>
          A IDE só faz consultas (leitura), com limite de linhas por resposta. Nunca grava no banco. Prefira um usuário
          só de leitura.
        </li>
      </ul>
    </Disclosure>
  );
}

export function DatabaseSection({
  client,
  projectId,
  sharedOverview,
  onSharedReload
}: {
  client: EngineClient;
  projectId: string;
  sharedOverview?: DatabaseOverview;
  onSharedReload?: () => void;
}) {
  if (sharedOverview) {
    return (
      <>
        <DatabaseSafetyNotes />
        <DatabaseBody
          client={client}
          projectId={projectId}
          overview={sharedOverview}
          onChanged={() => onSharedReload?.()}
        />
      </>
    );
  }

  return <DatabaseSectionRemote client={client} projectId={projectId} onSharedReload={onSharedReload} />;
}

function DatabaseSectionRemote({
  client,
  projectId,
  onSharedReload
}: {
  client: EngineClient;
  projectId: string;
  onSharedReload?: () => void;
}) {
  const load = useCallback(() => readDatabases(client, projectId), [client, projectId]);
  const overview = useAsyncResource(load, { keepPrevious: true });
  const onChanged = () => {
    onSharedReload?.();
    overview.reload();
  };

  return (
    <>
      <DatabaseSafetyNotes />
      <ResourceView
        resource={overview}
        loading="Lendo os bancos configurados…"
        fallbackError="Não foi possível ler os bancos deste projeto."
      >
        {(value) => <DatabaseBody client={client} projectId={projectId} overview={value} onChanged={onChanged} />}
      </ResourceView>
    </>
  );
}

interface BodyProps {
  client: EngineClient;
  projectId: string;
  overview: DatabaseOverview;
  onChanged: () => void;
}

function DatabaseBody({ client, projectId, overview, onChanged }: BodyProps) {
  const [form, setForm] = useState<FormState>(EMPTY);
  const [editing, setEditing] = useState(false);
  const [removing, setRemoving] = useState<string | null>(null);
  const [problem, setProblem] = useState<string | null>(null);
  const [needsPlan, setNeedsPlan] = useState<string | null>(null);
  const [warnings, setWarnings] = useState<string[]>([]);
  const { busy, error, notice, running, run } = useAction(onChanged);

  const sqlite = form.engine === SQLITE;
  const disabled = busy || overview.stableId === null;
  // O SQLite não tem senha: o cofre só faz falta para os campos dos bancos de rede.
  const networkDisabled = disabled || !overview.vaultAvailable;
  const update = (patch: Partial<FormState>) => setForm((current) => ({ ...current, ...patch }));
  const defaultPort = ENGINES.find((item) => item.value === form.engine)?.port;

  const submit = (event: FormEvent) => {
    event.preventDefault();
    const port = sqlite ? null : parseNumber(form.port, 1, 65535);
    const maxRows = parseNumber(form.maxRows, 1, MAX_ROWS_CEILING);
    if (port === 'invalid') return setProblem('A porta é um número de 1 a 65535. Deixe vazio para usar a padrão.');
    if (maxRows === 'invalid')
      return setProblem(`O limite de linhas vai de 1 a ${MAX_ROWS_CEILING}. Deixe vazio para usar o padrão.`);
    setProblem(null);

    const input: DatabaseInput = {
      id: form.id.trim(),
      engine: form.engine,
      ssl: form.ssl,
      maxRows,
      path: form.path.trim(),
      host: form.host.trim(),
      port,
      database: form.database.trim(),
      user: form.user.trim(),
      password: form.password
    };
    void run(() => saveDatabase(client, projectId, input), 'Não foi possível salvar o banco.', {
      name: 'save',
      success: (saved) => {
        // A senha sai da memória da tela assim que o motor a recebe.
        setForm(EMPTY);
        setEditing(false);
        setNeedsPlan(saved.declarationInSync ? null : input.id);
        setWarnings(saved.warnings);
        return input.engine === SQLITE
          ? `Banco "${input.id}" salvo neste computador. O Spock guardou só o caminho do arquivo.`
          : `Banco "${input.id}" salvo neste computador. A senha está no cofre do sistema.`;
      }
    });
  };

  const complete =
    form.id.trim() !== '' &&
    (sqlite
      ? form.path.trim() !== ''
      : form.host.trim() !== '' && form.database.trim() !== '' && form.user.trim() !== '' && form.password !== '');

  const remove = async (id: string) => {
    setRemoving(null);
    setWarnings([]);
    const sqliteRow = overview.databases.find((item) => item.id === id)?.engine === SQLITE;
    await run(() => removeDatabase(client, projectId, id), 'Não foi possível remover o banco.', {
      name: 'remove',
      target: id,
      success: () =>
        sqliteRow
          ? `Banco "${id}" removido deste computador. O arquivo do SQLite não foi tocado.`
          : `Banco "${id}" removido deste computador, junto com a senha do cofre.`
    });
  };

  const check = (id: string) =>
    run(() => checkDatabase(client, projectId, id), 'Não foi possível conferir o banco.', {
      name: 'check',
      target: id,
      success: (result) => result.message
    });

  return (
    <>
      {!overview.vaultAvailable ? (
        <InlineNotice tone="warning" title={`${overview.vaultName} indisponível`}>
          {overview.vaultHint ?? 'Este sistema não oferece armazenamento protegido de credenciais.'} Sem ele o Spock não
          guarda a senha, então os bancos de rede não podem ser configurados aqui. O SQLite não precisa dele.
        </InlineNotice>
      ) : null}
      {overview.stableId === null ? (
        <InlineNotice tone="warning" title="O projeto ainda não tem id">
          Planeje e aplique o Harness em <Link to={paths.configure}>Configurar</Link> para gravar o id no spock.yaml; só
          então o banco pode ser configurado.
        </InlineNotice>
      ) : null}
      {overview.node ? (
        <InlineNotice tone={overview.node.state === 'ok' ? 'success' : 'warning'} title="Node.js para o DBHub">
          {overview.node.message}
          {overview.node.state === 'ok'
            ? null
            : '. Sem um Node que sirva, o DBHub não inicia e nenhum banco chega à IDE. Instale ou atualize o Node.js e use "Conferir".'}
        </InlineNotice>
      ) : null}
      {error ? (
        <InlineNotice tone="danger">{error}</InlineNotice>
      ) : notice ? (
        <InlineNotice tone="success">{notice.text}</InlineNotice>
      ) : null}
      {warnings.length > 0 ? (
        <InlineNotice tone="warning" title="O banco foi salvo, mas pede atenção">
          <ul className={styles.plainList} aria-label="Avisos do banco">
            {warnings.map((warning) => (
              <li key={warning}>{warning}</li>
            ))}
          </ul>
        </InlineNotice>
      ) : null}
      {needsPlan ? (
        <InlineNotice tone="info" title="Falta declarar o banco no projeto">
          O banco "{needsPlan}" só existe neste computador até o spock.yaml declará-lo. Abra{' '}
          <Link to={paths.configure}>Configurar</Link>: o plano já traz a declaração, sem credencial, para você revisar
          e aprovar.
        </InlineNotice>
      ) : null}

      <PageSection title="Bancos deste projeto" description={formatDatabasesMeta(overview.databases.length)}>
        {overview.databases.length === 0 ? (
          <EmptyState title="Nenhum banco configurado">Preencha o formulário abaixo para ligar o primeiro.</EmptyState>
        ) : (
          <ul className={styles.rows} aria-label="Bancos configurados">
            {overview.databases.map((database) => (
              <DatabaseRow
                key={database.id}
                database={database}
                busy={busy}
                running={runningOn(running, database.id)}
                onCheck={() => void check(database.id)}
                onEdit={() => {
                  setForm(formFrom(database));
                  setEditing(true);
                  setProblem(null);
                }}
                onRemove={() => setRemoving(database.id)}
              />
            ))}
          </ul>
        )}
        {removing ? (
          <ConfirmAction
            label={`Remover o banco ${removing}`}
            confirmLabel="Remover deste computador"
            cancelLabel="Manter"
            busy={busy}
            onConfirm={() => void remove(removing)}
            onCancel={() => setRemoving(null)}
          >
            Isto apaga o que o Spock guarda neste computador (endereço, usuário e senha, ou o caminho do SQLite). A
            declaração no spock.yaml continua até um plano retirá-la.
          </ConfirmAction>
        ) : null}
      </PageSection>

      <PageSection
        title={editing ? `Editar o banco ${form.id}` : 'Ligar um banco'}
        description="Para PostgreSQL, MySQL, MariaDB e SQL Server (por rede) e SQLite (um arquivo dentro do projeto)."
      >
        <form className={styles.form} aria-label="Credenciais do banco" onSubmit={submit}>
          <SurfaceCard className={styles.formSection}>
            <h3 className={styles.formSectionTitle}>Identificação</h3>
            <div className={styles.formGrid}>
              <TextField
                label="Nome do banco neste projeto"
                fullWidth
                value={form.id}
                disabled={disabled || editing}
                onChange={(event) => update({ id: event.target.value })}
                helperText="Letras minúsculas, números e hífen, como em loja ou relatorios."
                slotProps={{ htmlInput: { spellCheck: false } }}
              />
              <SelectField
                label="Tipo de banco"
                fullWidth
                value={form.engine}
                disabled={disabled}
                onChange={(event) => update({ engine: String(event.target.value) })}
                options={ENGINES.map((item) => ({ label: item.label, value: item.value }))}
              />
            </div>
          </SurfaceCard>

          {sqlite ? (
            <SurfaceCard className={styles.formSection}>
              <h3 className={styles.formSectionTitle}>Arquivo</h3>
              <div className={styles.formGrid}>
                <TextField
                  className={styles.formSpan}
                  label="Arquivo do banco (SQLite)"
                  fullWidth
                  value={form.path}
                  disabled={disabled}
                  onChange={(event) => update({ path: event.target.value })}
                  helperText="Caminho dentro do projeto, como db/dev.sqlite. Não tem senha. Se o arquivo ainda não existir, o Spock salva e avisa, e deixa o banco de fora da IDE até ele existir."
                  slotProps={{ htmlInput: { spellCheck: false } }}
                />
              </div>
            </SurfaceCard>
          ) : (
            <SurfaceCard className={styles.formSection}>
              <h3 className={styles.formSectionTitle}>Conexão</h3>
              <div className={styles.formGrid}>
                <TextField
                  label="Endereço (host)"
                  fullWidth
                  value={form.host}
                  disabled={networkDisabled}
                  onChange={(event) => update({ host: event.target.value })}
                  helperText="Só o nome ou o IP, sem porta. Exemplo: localhost."
                  slotProps={{ htmlInput: { spellCheck: false } }}
                />
                <TextField
                  label="Porta"
                  fullWidth
                  value={form.port}
                  disabled={networkDisabled}
                  onChange={(event) => update({ port: event.target.value })}
                  helperText={`Vazio usa a padrão do ${engineLabel(form.engine)}${defaultPort ? ` (${defaultPort})` : ''}.`}
                  slotProps={{ htmlInput: { inputMode: 'numeric' } }}
                />
                <TextField
                  label="Nome do banco de dados"
                  fullWidth
                  value={form.database}
                  disabled={networkDisabled}
                  onChange={(event) => update({ database: event.target.value })}
                  slotProps={{ htmlInput: { spellCheck: false } }}
                />
                <TextField
                  label="Usuário"
                  fullWidth
                  value={form.user}
                  disabled={networkDisabled}
                  onChange={(event) => update({ user: event.target.value })}
                  helperText="Prefira um usuário só de leitura: é a garantia mais forte de que nada será gravado."
                  slotProps={{ htmlInput: { spellCheck: false, autoComplete: 'off' } }}
                />
                <TextField
                  className={styles.formSpan}
                  label="Senha"
                  type="password"
                  autoComplete="off"
                  fullWidth
                  value={form.password}
                  disabled={networkDisabled}
                  onChange={(event) => update({ password: event.target.value })}
                  helperText={
                    editing
                      ? 'Digite a senha de novo: ela nunca volta para esta tela.'
                      : 'Vai direto para o cofre do sistema. Não é gravada no projeto nem no Git.'
                  }
                  slotProps={{ htmlInput: { spellCheck: false } }}
                />
                <div className={styles.formSpan}>
                  <Checkbox
                    label="Exigir conexão segura (SSL)"
                    checked={form.ssl}
                    disabled={networkDisabled}
                    onChange={(_, checked) => update({ ssl: checked })}
                  />
                </div>
              </div>
            </SurfaceCard>
          )}

          <SurfaceCard className={styles.formSection}>
            <h3 className={styles.formSectionTitle}>Consulta</h3>
            <div className={styles.formGrid}>
              <TextField
                className={styles.formSpan}
                label="Limite de linhas por consulta"
                fullWidth
                value={form.maxRows}
                disabled={disabled}
                onChange={(event) => update({ maxRows: event.target.value })}
                helperText={`Vazio usa 500. O máximo é ${MAX_ROWS_CEILING}.`}
                slotProps={{ htmlInput: { inputMode: 'numeric' } }}
              />
            </div>
          </SurfaceCard>

          {problem ? <InlineNotice tone="danger">{problem}</InlineNotice> : null}
          <div className={styles.rowActions}>
            <Button type="submit" variant="contained" disabled={(sqlite ? disabled : networkDisabled) || !complete}>
              {running?.name === 'save' ? 'Salvando…' : 'Salvar neste computador'}
            </Button>
            {editing ? (
              <Button
                type="button"
                variant="outlined"
                disabled={busy}
                onClick={() => {
                  setForm(EMPTY);
                  setEditing(false);
                  setProblem(null);
                }}
              >
                Cancelar
              </Button>
            ) : null}
          </div>
        </form>
      </PageSection>
    </>
  );
}

interface RowProps {
  database: DatabaseView;
  busy: boolean;
  running: string | null;
  onCheck: () => void;
  onEdit: () => void;
  onRemove: () => void;
}

function DatabaseRow({ database, busy, running, onCheck, onEdit, onRemove }: RowProps) {
  const network = database.engine !== 'sqlite';
  const connection = database.local
    ? `${database.local.user}@${database.local.host}${database.local.port ? `:${database.local.port}` : ''}/${database.local.database}`
    : database.path;

  return (
    <li>
      <SurfaceCard className={rowStyles.card}>
        <div className={rowStyles.header}>
          <div className={rowStyles.titles}>
            <h3 className={rowStyles.name}>
              {database.id} · {engineLabel(database.engine)}
            </h3>
            {connection ? <p className={rowStyles.blurb}>{connection}</p> : null}
          </div>
          <div className={rowStyles.badges}>
            <StatusChip tone={database.declared ? 'success' : 'warning'}>
              {database.declared ? 'Declarado no projeto' : 'Falta declarar no projeto'}
            </StatusChip>
            {network ? (
              <StatusChip tone={database.passwordStored ? 'success' : 'warning'}>
                {database.passwordStored ? 'Senha no cofre' : 'Sem senha neste computador'}
              </StatusChip>
            ) : null}
            {database.fileExists === false ? <StatusChip tone="warning">Arquivo não encontrado</StatusChip> : null}
            <StatusChip tone={database.configured ? 'success' : 'neutral'}>
              {database.configured ? 'Pronto para a IDE' : 'Não configurado aqui'}
            </StatusChip>
          </div>
        </div>
        <div className={rowStyles.actions}>
          {network ? (
            database.local ? (
              <Button variant="outlined" size="small" disabled={busy} onClick={onCheck}>
                {running === 'check' ? 'Conferindo…' : 'Conferir endereço'}
              </Button>
            ) : null
          ) : database.path ? (
            <Button variant="outlined" size="small" disabled={busy} onClick={onCheck}>
              {running === 'check' ? 'Conferindo…' : 'Conferir arquivo'}
            </Button>
          ) : null}
          {network || database.savedHere ? (
            <Button variant="outlined" size="small" disabled={busy} onClick={onEdit}>
              {database.savedHere ? 'Editar' : 'Configurar aqui'}
            </Button>
          ) : null}
          {database.savedHere ? (
            <Button variant="outlined" size="small" disabled={busy} onClick={onRemove}>
              Remover
            </Button>
          ) : null}
        </div>
      </SurfaceCard>
    </li>
  );
}
