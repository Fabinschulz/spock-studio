import type { DatabaseView } from '@/shared/schema';

import type { DatabaseInput } from '../service/database-api';

export interface EngineOption {
  label: string;
  value: string;
  port?: number;
}

export const ENGINES: readonly EngineOption[] = [
  { label: 'PostgreSQL', value: 'postgres', port: 5432 },
  { label: 'MySQL', value: 'mysql', port: 3306 },
  { label: 'MariaDB', value: 'mariadb', port: 3306 },
  { label: 'SQL Server', value: 'sqlserver', port: 1433 },
  { label: 'SQLite', value: 'sqlite' }
];

export const SQLITE = 'sqlite';
export const MAX_ROWS_CEILING = 1000;
export const DEFAULT_MAX_ROWS = 500;
/** O spock.yaml aceita até cinco bancos por projeto (regra do motor ao declarar). */
export const MAX_DECLARED_DATABASES = 5;

// As mesmas regras do motor (DatabaseDeclaration e DatabaseConnectionRules): a tela só adianta o que ele recusaria.
const ID_PATTERN = /^[a-z][a-z0-9-]{1,30}$/;
const HOST_PATTERN = /^(?:[A-Za-z0-9](?:[A-Za-z0-9._-]{0,198}[A-Za-z0-9])?|\[[0-9A-Fa-f:.]{2,60}\])$/;
const SQLITE_FILE = /\.(db|sqlite|sqlite3)$/;

export interface ConnectionForm {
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

export const EMPTY_FORM: ConnectionForm = {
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

export type FieldName = 'id' | 'host' | 'port' | 'database' | 'user' | 'password' | 'path' | 'maxRows';
export type FormErrors = Partial<Record<FieldName, string>>;

export const isNetwork = (engine: string): boolean => engine !== SQLITE;

export function engineLabel(engine: string): string {
  return ENGINES.find((item) => item.value === engine)?.label ?? engine;
}

export function defaultPortOf(engine: string): number | undefined {
  return ENGINES.find((item) => item.value === engine)?.port;
}

/**
 * O nome do banco enquanto se digita: minúsculas, sem acento, espaço e sublinhado viram hífen, e o que o motor recusaria
 * (símbolos, começo que não é letra) some. Assim "Loja Matriz" vira "loja-matriz" em vez de um erro depois de salvar.
 */
export function slugifyId(text: string): string {
  return text
    .normalize('NFD')
    .replace(/[̀-ͯ]/g, '')
    .toLowerCase()
    .replace(/[\s_]+/g, '-')
    .replace(/[^a-z0-9-]/g, '')
    .replace(/^[^a-z]+/, '')
    .slice(0, 31);
}

/**
 * Quem cola `servidor:1433` no endereço quer dizer endereço e porta. Só separa quando o resto é um nome ou IP simples: um
 * IPv6 entre colchetes tem dois-pontos que não são porta.
 */
export function splitHostPort(text: string): { host: string; port: string } | null {
  const match = /^([A-Za-z0-9][A-Za-z0-9._-]*):(\d{1,5})$/.exec(text.trim());
  return match?.[1] && match[2] ? { host: match[1], port: match[2] } : null;
}

export function formFrom(database: DatabaseView): ConnectionForm {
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

/** Vazio vale "usar o padrão"; um número fora do intervalo é erro de quem digitou, não um valor a corrigir calado. */
export function parseNumber(text: string, min: number, max: number): number | null | 'invalid' {
  const trimmed = text.trim();
  if (trimmed === '') return null;
  const value = Number(trimmed);
  return Number.isInteger(value) && value >= min && value <= max ? value : 'invalid';
}

/**
 * O que falta ou está errado, campo a campo, só para o que se aplica ao tipo escolhido: o SQLite não tem endereço nem
 * senha, e o banco de rede não tem arquivo. Ao editar, o nome não muda e a senha precisa ser digitada de novo.
 */
export function validateForm(form: ConnectionForm, editing: boolean): FormErrors {
  const errors: FormErrors = {};
  const id = form.id.trim();
  if (!editing) {
    if (id === '') errors.id = 'Dê um nome ao banco.';
    else if (!ID_PATTERN.test(id))
      errors.id = 'Use de 2 a 31 caracteres: letras minúsculas, números e hífen, começando por letra. Exemplo: loja.';
  }

  if (isNetwork(form.engine)) {
    const host = form.host.trim();
    if (host === '') errors.host = 'Informe o endereço do servidor.';
    else if (!HOST_PATTERN.test(host)) errors.host = 'Só o nome ou o IP, sem porta nem barra. Exemplo: localhost.';
    if (parseNumber(form.port, 1, 65535) === 'invalid')
      errors.port = 'A porta é um número de 1 a 65535. Deixe vazio para usar a padrão.';
    if (form.database.trim() === '') errors.database = 'Informe o nome do banco de dados no servidor.';
    if (form.user.trim() === '') errors.user = 'Informe o usuário.';
    if (form.password === '')
      errors.password = editing
        ? 'Digite a senha de novo: ela nunca volta para esta tela.'
        : 'Informe a senha. Ela vai direto para o cofre do sistema.';
  } else {
    const path = form.path.trim();
    if (path === '') errors.path = 'Informe o arquivo, a partir da pasta do projeto. Exemplo: db/dev.sqlite.';
    else if (!SQLITE_FILE.test(path)) errors.path = 'O arquivo precisa terminar em .db, .sqlite ou .sqlite3.';
  }

  if (parseNumber(form.maxRows, 1, MAX_ROWS_CEILING) === 'invalid')
    errors.maxRows = `O limite de linhas vai de 1 a ${MAX_ROWS_CEILING}. Deixe vazio para usar o padrão.`;
  return errors;
}

/** O pedido ao motor. Só vale chamar depois de `validateForm` não achar nada. */
export function toInput(form: ConnectionForm): DatabaseInput {
  const network = isNetwork(form.engine);
  const port = network ? parseNumber(form.port, 1, 65535) : null;
  const maxRows = parseNumber(form.maxRows, 1, MAX_ROWS_CEILING);
  return {
    id: form.id.trim(),
    engine: form.engine,
    ssl: form.ssl,
    maxRows: maxRows === 'invalid' ? null : maxRows,
    path: form.path.trim(),
    host: form.host.trim(),
    port: port === 'invalid' ? null : port,
    database: form.database.trim(),
    user: form.user.trim(),
    password: form.password
  };
}

/** O endereço como se lê numa linha: `usuário@servidor:porta/banco`, ou o arquivo do SQLite. */
export function describeTarget(database: DatabaseView): string | null {
  if (database.local) {
    const { user, host, port, database: name } = database.local;
    return `${user}@${host}${port ? `:${port}` : ''}/${name}`;
  }
  return database.path;
}

export function formatDatabasesMeta(count: number): string {
  if (count === 0) return 'Nenhum banco';
  return `${count} ${count === 1 ? 'banco' : 'bancos'}`;
}
