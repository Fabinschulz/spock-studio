import { Disclosure, InlineNotice } from '@/shared/components';
import type { DatabaseOverview } from '@/shared/schema';
import { Button, Checkbox, Drawer, SelectField, TextField } from '@mariliz/ui-kit';
import { useRef, type FormEvent } from 'react';

import {
  DEFAULT_MAX_ROWS,
  defaultPortOf,
  ENGINES,
  engineLabel,
  isNetwork,
  MAX_ROWS_CEILING,
  type ConnectionForm,
  type FieldName,
  type FormErrors
} from '../domain/connection-form';
import styles from './connection-drawer.module.scss';

interface ConnectionDrawerProps {
  open: boolean;
  overview: DatabaseOverview;
  form: ConnectionForm;
  errors: FormErrors;
  editing: boolean;
  saving: boolean;
  /** O motor recusou ou falhou: o painel continua aberto, com o que a pessoa digitou. */
  error: string | null;
  onChange: (patch: Partial<ConnectionForm>) => void;
  onTouch: (field: FieldName) => void;
  onSubmit: () => void;
  onClose: () => void;
}

/**
 * A senha vai do campo ao motor e dele ao cofre do sistema. Nada disso é gravado no projeto, no Git ou em arquivo, e a
 * tela nunca recebe a senha de volta.
 */
function SafetyNotes() {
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

/** Cadastro e edição de uma conexão, em painel lateral: a lista e o trabalho continuam à vista por trás. */
export function ConnectionDrawer({
  open,
  overview,
  form,
  errors,
  editing,
  saving,
  error,
  onChange,
  onTouch,
  onSubmit,
  onClose
}: ConnectionDrawerProps) {
  const formRef = useRef<HTMLFormElement>(null);
  const network = isNetwork(form.engine);
  const locked = saving || overview.stableId === null;
  // O SQLite não tem senha: o cofre só faz falta para os campos dos bancos de rede.
  const networkLocked = locked || !overview.vaultAvailable;
  const defaultPort = defaultPortOf(form.engine);

  const field = (name: FieldName, disabled: boolean) => ({
    disabled,
    error: Boolean(errors[name]),
    onBlur: () => onTouch(name),
    fullWidth: true as const
  });

  const submit = (event: FormEvent) => {
    event.preventDefault();
    if (saving) return;
    onSubmit();
    // O erro só aparece depois do envio: o foco vai ao primeiro campo que precisa de atenção.
    requestAnimationFrame(() => formRef.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus());
  };

  return (
    <Drawer
      anchor="right"
      open={open}
      onClose={saving ? undefined : onClose}
      title={editing ? `Editar ${form.id}` : 'Novo banco'}
      description="PostgreSQL, MySQL, MariaDB e SQL Server (por rede) e SQLite (um arquivo dentro do projeto)."
    >
      <form ref={formRef} className={styles.form} aria-label="Credenciais do banco" noValidate onSubmit={submit}>
        <SafetyNotes />

        <fieldset className={styles.section}>
          <legend className={styles.legend}>Identificação</legend>
          <div className={styles.grid}>
            <TextField
              {...field('id', locked || editing)}
              label="Nome do banco neste projeto"
              value={form.id}
              onChange={(event) => onChange({ id: event.target.value })}
              helperText={errors.id ?? 'Letras minúsculas, números e hífen, como em loja ou relatorios.'}
              slotProps={{ htmlInput: { spellCheck: false } }}
            />
            <SelectField
              label="Tipo de banco"
              fullWidth
              value={form.engine}
              disabled={locked}
              onChange={(event) => onChange({ engine: String(event.target.value) })}
              options={ENGINES.map((item) => ({ label: item.label, value: item.value }))}
            />
          </div>
        </fieldset>

        {network ? (
          <>
            <fieldset className={styles.section}>
              <legend className={styles.legend}>Servidor</legend>
              <div className={styles.grid}>
                <TextField
                  {...field('host', networkLocked)}
                  label="Endereço (host)"
                  value={form.host}
                  onChange={(event) => onChange({ host: event.target.value })}
                  helperText={errors.host ?? 'Só o nome ou o IP, sem porta. Exemplo: localhost.'}
                  slotProps={{ htmlInput: { spellCheck: false } }}
                />
                <TextField
                  {...field('port', networkLocked)}
                  label="Porta"
                  value={form.port}
                  onChange={(event) => onChange({ port: event.target.value })}
                  helperText={
                    errors.port ??
                    `Vazio usa a padrão do ${engineLabel(form.engine)}${defaultPort ? ` (${defaultPort})` : ''}.`
                  }
                  slotProps={{ htmlInput: { inputMode: 'numeric' } }}
                />
                <TextField
                  {...field('database', networkLocked)}
                  className={styles.span}
                  label="Nome do banco de dados"
                  value={form.database}
                  onChange={(event) => onChange({ database: event.target.value })}
                  helperText={errors.database}
                  slotProps={{ htmlInput: { spellCheck: false } }}
                />
              </div>
            </fieldset>

            <fieldset className={styles.section}>
              <legend className={styles.legend}>Acesso</legend>
              <div className={styles.grid}>
                <TextField
                  {...field('user', networkLocked)}
                  className={styles.span}
                  label="Usuário"
                  value={form.user}
                  onChange={(event) => onChange({ user: event.target.value })}
                  helperText={
                    errors.user ?? 'Prefira um usuário só de leitura: é a garantia mais forte de que nada será gravado.'
                  }
                  slotProps={{ htmlInput: { spellCheck: false, autoComplete: 'off' } }}
                />
                <TextField
                  {...field('password', networkLocked)}
                  className={styles.span}
                  label="Senha"
                  type="password"
                  autoComplete="off"
                  value={form.password}
                  onChange={(event) => onChange({ password: event.target.value })}
                  helperText={
                    errors.password ??
                    (editing
                      ? 'Digite a senha de novo: ela nunca volta para esta tela.'
                      : 'Vai direto para o cofre do sistema. Não é gravada no projeto nem no Git.')
                  }
                  slotProps={{ htmlInput: { spellCheck: false } }}
                />
              </div>
            </fieldset>
          </>
        ) : (
          <fieldset className={styles.section}>
            <legend className={styles.legend}>Arquivo</legend>
            <TextField
              {...field('path', locked)}
              label="Arquivo do banco (SQLite)"
              value={form.path}
              onChange={(event) => onChange({ path: event.target.value })}
              helperText={
                errors.path ??
                'Caminho dentro do projeto, como db/dev.sqlite. Não tem senha. Se o arquivo ainda não existir, o Spock salva e avisa, e deixa o banco de fora da IDE até ele existir.'
              }
              slotProps={{ htmlInput: { spellCheck: false } }}
            />
          </fieldset>
        )}

        <fieldset className={styles.section}>
          <legend className={styles.legend}>Segurança e limites</legend>
          {network ? (
            <Checkbox
              label="Exigir conexão segura (SSL)"
              checked={form.ssl}
              disabled={networkLocked}
              onChange={(_, checked) => onChange({ ssl: checked })}
            />
          ) : null}
          <TextField
            {...field('maxRows', locked)}
            label="Limite de linhas por consulta"
            value={form.maxRows}
            onChange={(event) => onChange({ maxRows: event.target.value })}
            helperText={errors.maxRows ?? `Vazio usa ${DEFAULT_MAX_ROWS}. O máximo é ${MAX_ROWS_CEILING}.`}
            slotProps={{ htmlInput: { inputMode: 'numeric' } }}
          />
        </fieldset>

        {error ? <InlineNotice tone="danger">{error}</InlineNotice> : null}

        <div className={styles.footer}>
          <Button type="submit" variant="contained" disabled={saving || (network ? networkLocked : locked)}>
            {saving ? 'Salvando…' : 'Salvar neste computador'}
          </Button>
          <Button type="button" variant="outlined" disabled={saving} onClick={onClose}>
            Cancelar
          </Button>
        </div>
      </form>
    </Drawer>
  );
}
