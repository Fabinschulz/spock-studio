import type { SecurityFinding } from '@/shared/schema';

export type FindingKind = SecurityFinding['kind'];
export type FindingSeverity = SecurityFinding['severity'];
/** Quem resolve: o Spock, com a aprovação da pessoa, ou a própria pessoa. */
export type FindingOwner = 'spock' | 'you';

export const KIND_LABEL: Record<FindingKind, string> = {
  secret: 'Credencial',
  'unprotected-file': 'Arquivo sem proteção',
  'ai-permission': 'Permissão de IA'
};

export const OWNER_LABEL: Record<FindingOwner, string> = { spock: 'Spock corrige', you: 'Precisa de você' };

export const SEVERITY_LABEL: Record<FindingSeverity, string> = { high: 'Grave', medium: 'Atenção' };

const SEVERITY_RANK: Record<FindingSeverity, number> = { high: 0, medium: 1 };

/** A pasta de primeiro nível; o que fica direto na raiz do projeto cai em `ROOT_DIRECTORY`. */
export const ROOT_DIRECTORY = '.';

export const ownerOf = (finding: SecurityFinding): FindingOwner => (finding.fixable ? 'spock' : 'you');

export function directoryOf(path: string): string {
  const parts = path.split(/[\\/]/);
  return parts.length > 1 ? (parts[0] ?? ROOT_DIRECTORY) : ROOT_DIRECTORY;
}

export const directoryLabel = (directory: string) =>
  directory === ROOT_DIRECTORY ? 'Raiz do projeto' : `${directory}/`;

/** `arquivo:linha`. Só a localização: o valor encontrado nunca sai do motor. */
export const locationOf = (finding: SecurityFinding) =>
  finding.line === null ? finding.path : `${finding.path}:${finding.line}`;

export type FindingSort = 'severity' | 'path' | 'kind';
export type FindingGrouping = 'rule' | 'severity' | 'path' | 'none';
export type FindingDensity = 'compact' | 'detailed';

export interface FindingFilters {
  query: string;
  severity: FindingSeverity | 'all';
  kind: FindingKind | 'all';
  owner: FindingOwner | 'all';
  directory: string;
}

export interface FindingView extends FindingFilters {
  sort: FindingSort;
  group: FindingGrouping;
  density: FindingDensity;
  /** O achado aberto no painel. */
  selected: string | null;
}

export const ALL = 'all';

export const DEFAULT_VIEW: FindingView = {
  query: '',
  severity: ALL,
  kind: ALL,
  owner: ALL,
  directory: ALL,
  sort: 'severity',
  group: 'rule',
  density: 'compact',
  selected: null
};

export const FILTER_KEYS = [
  'query',
  'severity',
  'kind',
  'owner',
  'directory'
] as const satisfies readonly (keyof FindingFilters)[];

function matchesQuery(finding: SecurityFinding, query: string): boolean {
  const needle = query.trim().toLocaleLowerCase('pt-BR');
  if (!needle) return true;
  return [finding.title, finding.path, finding.rule, KIND_LABEL[finding.kind]].some((text) =>
    text.toLocaleLowerCase('pt-BR').includes(needle)
  );
}

/** `except` ignora um filtro: é o que dá a cada opção a contagem que ela teria se fosse escolhida. */
export function matchesFilters(
  finding: SecurityFinding,
  filters: FindingFilters,
  except?: keyof FindingFilters
): boolean {
  return (
    (except === 'query' || matchesQuery(finding, filters.query)) &&
    (except === 'severity' || filters.severity === ALL || finding.severity === filters.severity) &&
    (except === 'kind' || filters.kind === ALL || finding.kind === filters.kind) &&
    (except === 'owner' || filters.owner === ALL || ownerOf(finding) === filters.owner) &&
    (except === 'directory' || filters.directory === ALL || directoryOf(finding.path) === filters.directory)
  );
}

export const filterFindings = (findings: readonly SecurityFinding[], filters: FindingFilters) =>
  findings.filter((finding) => matchesFilters(finding, filters));

/** Quantos passam em cada valor de um filtro, com os outros filtros valendo. */
export function facetCounts(
  findings: readonly SecurityFinding[],
  filters: FindingFilters,
  facet: Exclude<keyof FindingFilters, 'query'>
): Map<string, number> {
  const counts = new Map<string, number>();
  for (const finding of findings) {
    if (!matchesFilters(finding, filters, facet)) continue;
    const value = facetValue(finding, facet);
    counts.set(value, (counts.get(value) ?? 0) + 1);
  }
  return counts;
}

function facetValue(finding: SecurityFinding, facet: Exclude<keyof FindingFilters, 'query'>): string {
  switch (facet) {
    case 'severity':
      return finding.severity;
    case 'kind':
      return finding.kind;
    case 'owner':
      return ownerOf(finding);
    case 'directory':
      return directoryOf(finding.path);
  }
}

export const directoriesOf = (findings: readonly SecurityFinding[]) =>
  [...new Set(findings.map((finding) => directoryOf(finding.path)))].sort((a, b) =>
    a === ROOT_DIRECTORY ? -1 : b === ROOT_DIRECTORY ? 1 : a.localeCompare(b, 'pt-BR')
  );

const byPath = (a: SecurityFinding, b: SecurityFinding) =>
  a.path.localeCompare(b.path, 'pt-BR') || (a.line ?? 0) - (b.line ?? 0);
const bySeverity = (a: SecurityFinding, b: SecurityFinding) => SEVERITY_RANK[a.severity] - SEVERITY_RANK[b.severity];
const byKind = (a: SecurityFinding, b: SecurityFinding) =>
  KIND_LABEL[a.kind].localeCompare(KIND_LABEL[b.kind], 'pt-BR');

const COMPARE: Record<FindingSort, (a: SecurityFinding, b: SecurityFinding) => number> = {
  severity: (a, b) => bySeverity(a, b) || byPath(a, b),
  path: (a, b) => byPath(a, b) || bySeverity(a, b),
  kind: (a, b) => byKind(a, b) || bySeverity(a, b) || byPath(a, b)
};

export const sortFindings = (findings: readonly SecurityFinding[], sort: FindingSort) =>
  [...findings].sort(COMPARE[sort]);

export interface FindingGroup {
  key: string;
  title: string;
  /** A orientação comum a todo o grupo, para ser dita uma vez só; nula quando os achados pedem coisas diferentes. */
  advice: string | null;
  /** A mais alta entre os achados do grupo. */
  severity: FindingSeverity;
  findings: SecurityFinding[];
}

function makeGroup(key: string, title: string, findings: SecurityFinding[]): FindingGroup {
  const advice = findings[0]?.advice ?? null;
  const shared = findings.every((finding) => finding.advice === advice);
  const severity = findings.some((finding) => finding.severity === 'high') ? 'high' : 'medium';
  return { key, title, advice: shared ? advice : null, severity, findings };
}

function groupOf(finding: SecurityFinding, grouping: Exclude<FindingGrouping, 'none'>): [key: string, title: string] {
  switch (grouping) {
    case 'rule':
      return [finding.rule, finding.title];
    case 'severity':
      return [finding.severity, SEVERITY_LABEL[finding.severity]];
    case 'path':
      return [finding.path, finding.path];
  }
}

/**
 * Agrupa achados já filtrados e ordenados; a ordem de dentro de cada grupo é a da lista. Os grupos vêm do mais grave para o
 * menos grave, e, entre iguais, do maior para o menor.
 */
export function groupFindings(findings: readonly SecurityFinding[], grouping: FindingGrouping): FindingGroup[] {
  if (findings.length === 0) return [];
  if (grouping === 'none') return [makeGroup('all', 'Todos os achados', [...findings])];

  const buckets = new Map<string, { title: string; items: SecurityFinding[] }>();
  for (const finding of findings) {
    const [key, title] = groupOf(finding, grouping);
    const bucket = buckets.get(key);
    if (bucket) bucket.items.push(finding);
    else buckets.set(key, { title, items: [finding] });
  }
  const groups = [...buckets].map(([key, { title, items }]) => makeGroup(key, title, items));
  if (grouping === 'path') return groups;
  return groups.sort(
    (a, b) => SEVERITY_RANK[a.severity] - SEVERITY_RANK[b.severity] || b.findings.length - a.findings.length
  );
}

export interface FindingSummary {
  total: number;
  high: number;
  medium: number;
  files: number;
  fixable: number;
  manual: number;
}

export function summarize(findings: readonly SecurityFinding[]): FindingSummary {
  const high = findings.filter((finding) => finding.severity === 'high').length;
  const fixable = findings.filter((finding) => finding.fixable).length;
  return {
    total: findings.length,
    high,
    medium: findings.length - high,
    files: new Set(findings.map((finding) => finding.path)).size,
    fixable,
    manual: findings.length - fixable
  };
}

export const hasFilters = (filters: FindingFilters) => FILTER_KEYS.some((key) => filters[key] !== DEFAULT_VIEW[key]);

/** Nomes curtos na URL: a tela volta com os mesmos filtros, a mesma forma e o mesmo achado aberto. */
const PARAM: Record<keyof FindingView, string> = {
  query: 'busca',
  severity: 'gravidade',
  kind: 'categoria',
  owner: 'quem',
  directory: 'pasta',
  sort: 'ordem',
  group: 'agrupar',
  density: 'densidade',
  selected: 'achado'
};

const oneOf = <T extends string>(value: string | null, options: readonly T[], fallback: T): T =>
  options.includes(value as T) ? (value as T) : fallback;

export function readView(params: URLSearchParams): FindingView {
  return {
    query: params.get(PARAM.query) ?? '',
    severity: oneOf(params.get(PARAM.severity), ['high', 'medium'] as const, ALL),
    kind: oneOf(params.get(PARAM.kind), ['secret', 'unprotected-file', 'ai-permission'] as const, ALL),
    owner: oneOf(params.get(PARAM.owner), ['spock', 'you'] as const, ALL),
    directory: params.get(PARAM.directory) || ALL,
    sort: oneOf(params.get(PARAM.sort), ['severity', 'path', 'kind'] as const, DEFAULT_VIEW.sort),
    group: oneOf(params.get(PARAM.group), ['rule', 'severity', 'path', 'none'] as const, DEFAULT_VIEW.group),
    density: oneOf(params.get(PARAM.density), ['compact', 'detailed'] as const, DEFAULT_VIEW.density),
    selected: params.get(PARAM.selected) || null
  };
}

/** Só o que difere do padrão vai para a URL. */
export function writeView(view: FindingView): URLSearchParams {
  const params = new URLSearchParams();
  for (const key of Object.keys(PARAM) as (keyof FindingView)[]) {
    const value = view[key];
    if (value !== null && value !== DEFAULT_VIEW[key]) params.set(PARAM[key], value);
  }
  return params;
}
