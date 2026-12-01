/**
 * O que sai do computador num relatório de erro passa por aqui. A regra é a do registro do host (`diagnostic_log.rs`):
 * segredos e caminhos de pasta viram marcadores, e o que não é indispensável para corrigir o erro é removido. Pura e sem
 * importar o SDK, para o teste cobrir exatamente o que seria enviado.
 */

const SECRET = '[segredo]';
const PATH = '[caminho]';
const EMAIL = '[email]';

// Chaves de provedores (sk-..., ghp_..., xoxb-...), JWT e textos longos de base64 ou hexadecimal.
const TOKEN_SHAPES = [
  /\b(?:sk|pk|rk)-[A-Za-z0-9_-]{8,}\b/g,
  /\b(?:ghp|gho|ghu|ghs|github_pat)_[A-Za-z0-9_]{8,}\b/g,
  /\bxox[abprs]-[A-Za-z0-9-]{8,}\b/g,
  /\beyJ[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]*\b/g,
  /\b[A-Fa-f0-9]{32,}\b/g,
  // Sem a barra: ela deixaria um caminho de arquivo comprido parecer um segredo.
  /\b[A-Za-z0-9+_-]{40,}={0,2}(?![A-Za-z0-9])/g
];

// "Bearer abc", "api_key=valor", "Password: valor": o valor some, o nome da chave fica para o erro continuar legível.
const BEARER = /\b(Bearer|Basic)\s+[^\s'",;]+/gi;
const CREDENTIAL_PAIR =
  /\b(api[_-]?key|apikey|token|secret|passwd|password|pwd|credential|authorization|access[_-]?key)(\s*[=:]\s*)("[^"]*"|'[^']*'|[^\s'",;&]+)/gi;

// C:\Users\ana\loja, \\servidor\pasta, /home/ana/loja, /Users/ana/loja e as raízes comuns de um sistema Unix.
const WINDOWS_PATH = /\b[A-Za-z]:\\[^\s'"<>|?*]+/g;
const UNC_PATH = /\\\\[^\s\\'"]+\\[^\s'"<>|?*]+/g;
const UNIX_PATH = /(?<![\w:/])\/(?:home|Users|root|mnt|opt|var|tmp|etc|srv|private)\/[^\s'"<>]+/g;
const EMAIL_ADDRESS = /\b[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}\b/g;

/** Só o que identifica a máquina ou a pessoa: é o que cabe num nome de arquivo do rastro da pilha, que não tem segredo. */
export function scrubLocation(text: string): string {
  return text
    .replace(WINDOWS_PATH, PATH)
    .replace(UNC_PATH, PATH)
    .replace(UNIX_PATH, PATH)
    .replace(EMAIL_ADDRESS, EMAIL);
}

export function scrubText(text: string): string {
  // O `Bearer` vem primeiro: "Authorization: Bearer abc" casaria como par e deixaria o `abc` para trás.
  let result = text
    .replace(BEARER, (_all, scheme: string) => `${scheme} ${SECRET}`)
    .replace(CREDENTIAL_PAIR, (_all, name: string, separator: string) => `${name}${separator}${SECRET}`);
  for (const shape of TOKEN_SHAPES) result = result.replace(shape, SECRET);
  return scrubLocation(result);
}

interface Frame {
  filename?: string;
  abs_path?: string;
  module?: string;
  function?: string;
  vars?: unknown;
  [key: string]: unknown;
}

interface ExceptionValue {
  type?: string;
  value?: string;
  stacktrace?: { frames?: Frame[]; [key: string]: unknown };
  [key: string]: unknown;
}

/** O pedaço do evento que a regra conhece; o resto do formato é do SDK e passa como veio, se não for removido. */
interface ReportEvent {
  message?: string;
  exception?: { values?: ExceptionValue[] };
  contexts?: Record<string, unknown>;
  tags?: Record<string, unknown>;
  [key: string]: unknown;
}

// O que só a máquina e o código do app sabem: some tudo o mais, inclusive o que o SDK acrescenta por conta própria.
const REMOVED = [
  'request',
  'user',
  'server_name',
  'breadcrumbs',
  'extra',
  'modules',
  'logentry',
  'spans',
  'transaction',
  'transaction_info'
] as const;

// Sistema e navegador ajudam a reproduzir; o resto dos contextos (dispositivo, memória, cultura, rastro) não.
const KEPT_CONTEXTS = new Set(['os', 'browser', 'runtime', 'app']);

function scrubFrame(frame: Frame): Frame {
  const clean: Frame = { ...frame };
  // O valor das variáveis locais pode ter qualquer coisa: o SDK não as coleta no navegador, e aqui nunca saem.
  delete clean.vars;
  // Só a localização: a regra de segredos apagaria nomes de arquivo compridos, e um nome de arquivo não guarda segredo.
  if (typeof clean.filename === 'string') clean.filename = scrubLocation(clean.filename);
  if (typeof clean.abs_path === 'string') clean.abs_path = scrubLocation(clean.abs_path);
  if (typeof clean.module === 'string') clean.module = scrubLocation(clean.module);
  return clean;
}

function scrubException(value: ExceptionValue): ExceptionValue {
  const clean: ExceptionValue = { ...value };
  if (typeof clean.value === 'string') clean.value = scrubText(clean.value);
  const frames = clean.stacktrace?.frames;
  if (clean.stacktrace && frames) clean.stacktrace = { ...clean.stacktrace, frames: frames.map(scrubFrame) };
  return clean;
}

/**
 * Da requisição só o identificador do navegador sobrevive: é dele que o serviço tira o sistema operacional e a versão do
 * navegador interno. A URL (que pode ter o caminho de uma tela), a referência e os cookies não saem.
 */
function userAgentOf(request: unknown): string | null {
  const headers = (request as { headers?: Record<string, unknown> } | undefined)?.headers;
  const agent = headers?.['User-Agent'] ?? headers?.['user-agent'];
  return typeof agent === 'string' ? scrubLocation(agent) : null;
}

/** Devolve uma cópia limpa do evento. O tipo é o do SDK; aqui só se conhece o que a regra mexe. */
export function scrubEvent<T extends object>(event: T): T {
  const clean: ReportEvent = { ...(event as ReportEvent) };
  const userAgent = userAgentOf(clean.request);

  for (const key of REMOVED) delete clean[key];
  if (userAgent !== null) clean.request = { headers: { 'User-Agent': userAgent } };
  if (typeof clean.message === 'string') clean.message = scrubText(clean.message);
  if (clean.exception?.values)
    clean.exception = { ...clean.exception, values: clean.exception.values.map(scrubException) };
  if (clean.contexts)
    clean.contexts = Object.fromEntries(Object.entries(clean.contexts).filter(([name]) => KEPT_CONTEXTS.has(name)));
  if (clean.tags)
    clean.tags = Object.fromEntries(
      Object.entries(clean.tags).map(([name, tag]) => [name, typeof tag === 'string' ? scrubText(tag) : tag])
    );

  return clean as T;
}
