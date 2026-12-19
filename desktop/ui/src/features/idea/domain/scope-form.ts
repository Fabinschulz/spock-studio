import type { ProjectScope } from '@/shared/schema';

export type CreateChoice = '' | 'frontend' | 'backend' | 'both';
export type ApiChoice = '' | 'none' | 'local' | 'repository' | 'openapi';
export type WhereChoice = '' | 'local' | 'existing-remote' | 'new-remote';

export interface ScopeForm {
  create: CreateChoice;
  api: ApiChoice;
  location: string;
  summary: string;
  where: WhereChoice;
  repositoryUrl: string;
  /** O nome de um projeto já autorizado no Spock; vazio quando não há referência. */
  reference: string;
}

/** Onde o código vive já vem em "pasta local": é o caso comum, e a pessoa só troca se for outro. */
export const EMPTY_SCOPE_FORM: ScopeForm = {
  create: '',
  api: '',
  location: '',
  summary: '',
  where: 'local',
  repositoryUrl: '',
  reference: ''
};

export const MAX_LOCATION = 500;
export const MAX_SUMMARY = 500;

export type ScopeField = 'create' | 'api' | 'location' | 'where' | 'repositoryUrl';

export interface ScopeValidation {
  /** Só vem quando todas as perguntas obrigatórias estão respondidas e válidas. */
  scope: ProjectScope | null;
  /** O que está errado numa resposta já dada: aparece junto do campo. */
  errors: Partial<Record<ScopeField, string>>;
  /** O que ainda não foi respondido: aparece como resumo perto do botão. */
  missing: string[];
}

const SCP_LIKE = /^git@[A-Za-z0-9._-]+:[A-Za-z0-9._/~-]+$/;
const SCHEME = /^[A-Za-z][A-Za-z0-9+.-]*:\/\//;
const SECRET_QUERY =
  /(^|[?&;])(access_?token|auth_?token|token|api_?key|apikey|key|secret|password|passwd|pwd|auth|sig|signature|x-amz-signature|x-amz-credential|x-amz-security-token)=/i;

/** As mesmas regras do motor, para a pessoa ver o problema antes de enviar; quem decide é o motor. */
export function remoteProblem(value: string, allowGit: boolean): string | null {
  if (value.length > MAX_LOCATION) return `O endereço tem até ${MAX_LOCATION} caracteres.`;
  if (/\s/.test(value)) return 'O endereço não pode ter espaços.';
  if (allowGit && SCP_LIKE.test(value)) return null;
  let url: URL;
  try {
    url = new URL(value);
  } catch {
    return allowGit
      ? 'Informe um endereço http, https ou git.'
      : 'Informe o endereço http ou https do Swagger/OpenAPI.';
  }
  const protocols = allowGit ? ['http:', 'https:', 'git:'] : ['http:', 'https:'];
  if (!protocols.includes(url.protocol) || url.hostname.length === 0) {
    return allowGit ? 'Use um endereço http, https ou git.' : 'Use um endereço http ou https.';
  }
  if (url.username || url.password) {
    return 'Não coloque usuário e senha no endereço; use a credencial do git ou do provedor.';
  }
  return SECRET_QUERY.test(url.search) ? 'Não coloque token ou chave no endereço.' : null;
}

function localProblem(value: string): string | null {
  if (value.length > MAX_LOCATION) return `O caminho tem até ${MAX_LOCATION} caracteres.`;
  if (SCHEME.test(value)) return 'Para uma pasta local, informe o caminho, não um endereço.';
  return value.split(/[\\/]/).includes('..') ? 'O caminho da pasta não pode ter "..".' : null;
}

export function validateScope(form: ScopeForm): ScopeValidation {
  const errors: ScopeValidation['errors'] = {};
  const missing: string[] = [];
  const location = form.location.trim();
  const repositoryUrl = form.repositoryUrl.trim();

  if (form.create === '') missing.push('o que o Spock deve criar');

  if (form.api === '') {
    missing.push('se já existe um sistema para integrar');
  } else if (form.api === 'none') {
    if (form.create === 'frontend') {
      errors.api =
        'Com só o frontend, é preciso informar o sistema ou a API que já existe. Se o backend ainda não existe, escolha "Frontend e backend".';
    }
  } else if (location.length === 0) {
    missing.push(
      form.api === 'local'
        ? 'a pasta do sistema existente'
        : form.api === 'repository'
          ? 'o repositório do sistema existente'
          : 'o endereço do Swagger'
    );
  } else {
    const problem = form.api === 'local' ? localProblem(location) : remoteProblem(location, form.api === 'repository');
    if (problem) errors.location = problem;
  }

  if (form.where === '') {
    missing.push('onde o código do projeto vive');
  } else if (form.where === 'existing-remote') {
    if (repositoryUrl.length === 0) missing.push('o endereço do repositório remoto');
    else {
      const problem = remoteProblem(repositoryUrl, true);
      if (problem) errors.repositoryUrl = problem;
    }
  }

  if (
    form.create === '' ||
    form.api === '' ||
    form.where === '' ||
    missing.length > 0 ||
    Object.keys(errors).length > 0
  ) {
    return { scope: null, errors, missing };
  }

  const scope: ProjectScope = { create: form.create };
  if (form.api !== 'none') {
    const summary = form.summary.trim();
    scope.existingApi = { kind: form.api, location, ...(summary ? { summary: summary.slice(0, MAX_SUMMARY) } : {}) };
  }
  scope.repository = { where: form.where, ...(form.where === 'existing-remote' ? { url: repositoryUrl } : {}) };
  if (form.reference.trim()) scope.visualReference = form.reference.trim();
  return { scope, errors, missing };
}

export const CREATE_LABELS = {
  frontend: 'Só o frontend',
  backend: 'Só o backend',
  both: 'Frontend e backend'
} as const;

export const API_KIND_LABELS = {
  local: 'Pasta local',
  repository: 'Repositório',
  openapi: 'Swagger/OpenAPI'
} as const;

export const WHERE_LABELS = {
  local: 'Nesta pasta local',
  'existing-remote': 'Num repositório remoto que já existe',
  'new-remote': 'Num repositório remoto a criar depois'
} as const;

export const LAYOUT_LABELS = {
  dedicated: 'repositório só deste projeto (o app fica na raiz)',
  monorepo: 'monorepo (o app fica em uma subpasta)'
} as const;

function describeAuth(auth: NonNullable<NonNullable<ProjectScope['existingApi']>['auth']>): string {
  if (auth.kind === 'api-key-header') return `chave no cabeçalho ${auth.header ?? ''}, sem renovação de sessão`;
  return auth.kind === 'session-cookie' ? 'sessão por cookie, com renovação' : 'sem autenticação';
}

/** O escopo em linhas curtas, para o resumo no topo das etapas e o pedido ao agente. */
export function describeScope(scope: ProjectScope): string[] {
  const lines = [`O Spock cria: ${CREATE_LABELS[scope.create].toLowerCase()}.`];
  if (scope.existingApi) {
    lines.push(
      `Sistema existente (${API_KIND_LABELS[scope.existingApi.kind].toLowerCase()}): ${scope.existingApi.location}${
        scope.existingApi.summary ? `. ${scope.existingApi.summary}` : ''
      }`
    );
  }
  if (scope.existingApi?.auth) {
    lines.push(`Autenticação do sistema existente: ${describeAuth(scope.existingApi.auth)}.`);
  }
  if (scope.repository) {
    lines.push(
      `Código do projeto: ${WHERE_LABELS[scope.repository.where].toLowerCase()}${
        scope.repository.url ? `: ${scope.repository.url}` : ''
      }.`
    );
    if (scope.repository.layout) {
      lines.push(`Organização do repositório: ${LAYOUT_LABELS[scope.repository.layout]}.`);
    }
  }
  if (scope.visualReference) lines.push(`Referência visual: ${scope.visualReference}.`);
  return lines;
}
