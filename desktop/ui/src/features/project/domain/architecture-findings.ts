import type { ArchitectureFinding, ProjectArchitecture } from '@/shared/schema';

/** O nome curto de cada regra da análise; um código novo do motor aparece com o próprio código. */
const RULE_LABELS: Record<string, string> = {
  'dependency-direction': 'Direção de dependência',
  'framework-in-domain': 'Framework no domínio',
  'infrastructure-in-application': 'Infraestrutura na aplicação',
  'feature-cross-import': 'Import entre features',
  'shared-imports-feature': 'shared importa feature',
  'no-layer-lint': 'Sem lint de camadas',
  'large-file': 'Arquivo grande',
  'untested-project': 'Projeto sem teste',
  'untested-feature': 'Feature sem teste'
};

export const ruleLabel = (code: string) => RULE_LABELS[code] ?? code;

/** As camadas como o motor as escreve nos títulos dos achados. */
const LAYER_LABELS: Record<string, string> = {
  domain: 'domínio',
  application: 'aplicação',
  infrastructure: 'infraestrutura',
  host: 'host',
  shared: 'compartilhado',
  tests: 'testes'
};

export const layerLabel = (layer: string) => LAYER_LABELS[layer] ?? 'camada não reconhecida';

export interface FindingEnd {
  name: string;
  /** A camada ou o tipo do lado ("aplicação", "feature"). */
  kind?: string;
}

export interface FindingFlow {
  from: FindingEnd;
  relation: string;
  to: FindingEnd;
}

export interface FindingFile {
  path: string;
  details: string[];
}

export interface FindingView {
  finding: ArchitectureFinding;
  rule: string;
  /** Origem e destino, lidos do título que o motor escreve; nulo quando o título não tem esse formato. */
  flow: FindingFlow | null;
  /** O total de imports que o motor contou: a evidência pode trazer só os primeiros. */
  imports: number | null;
  files: FindingFile[];
}

const PATTERNS: { codes: string[]; pattern: RegExp; read: (match: RegExpMatchArray) => FindingFlow }[] = [
  {
    codes: ['dependency-direction'],
    pattern: /^(.+?) \((.+?)\) depende de (.+?) \((.+?)\)$/,
    read: ([, from = '', fromKind, to = '', toKind]) => ({
      from: { name: from, kind: fromKind },
      relation: 'depende de',
      to: { name: to, kind: toKind }
    })
  },
  {
    codes: ['framework-in-domain', 'infrastructure-in-application'],
    pattern: /^(.+?) \((.+?)\) usa (.+)$/,
    read: ([, from = '', fromKind, to = '']) => ({
      from: { name: from, kind: fromKind },
      relation: 'usa',
      to: { name: to }
    })
  },
  {
    codes: ['feature-cross-import'],
    pattern: /^A feature (.+?) importa o interior da feature (.+?) \(\d+ imports?\)$/,
    read: ([, from = '', to = '']) => ({
      from: { name: from, kind: 'feature' },
      relation: 'importa o interior de',
      to: { name: to, kind: 'feature' }
    })
  },
  {
    codes: ['shared-imports-feature'],
    pattern: /^shared importa a feature (.+?) \(\d+ imports?\)$/,
    read: ([, to = '']) => ({ from: { name: 'shared' }, relation: 'importa', to: { name: to, kind: 'feature' } })
  }
];

function flowOf(finding: ArchitectureFinding): FindingFlow | null {
  const known = PATTERNS.find((item) => item.codes.includes(finding.code));
  const match = known ? finding.title.match(known.pattern) : null;
  return known && match ? known.read(match) : null;
}

function importsOf(finding: ArchitectureFinding): number | null {
  const counted = /\((\d+) imports?\)$/.exec(finding.title);
  if (counted) return Number(counted[1]);
  const listed = finding.evidence.filter((item) => item.detail?.startsWith('import ')).length;
  return listed > 0 ? listed : null;
}

/** A evidência agrupada por arquivo, na ordem em que veio: um arquivo com três imports é uma linha com três detalhes. */
function filesOf(finding: ArchitectureFinding): FindingFile[] {
  const files = new Map<string, string[]>();
  for (const item of finding.evidence) {
    const details = files.get(item.path) ?? [];
    if (item.detail) details.push(item.detail);
    files.set(item.path, details);
  }
  return [...files].map(([path, details]) => ({ path, details }));
}

export function viewFinding(finding: ArchitectureFinding): FindingView {
  return {
    finding,
    rule: ruleLabel(finding.code),
    flow: flowOf(finding),
    imports: importsOf(finding),
    files: filesOf(finding)
  };
}

/** Busca no que a pessoa lê no achado: título, regra, código, caminhos e detalhes. */
export function matchesFinding(view: FindingView, query: string): boolean {
  const needle = query.trim().toLocaleLowerCase('pt-BR');
  if (!needle) return true;
  const { finding } = view;
  const hay = [
    finding.title,
    finding.code,
    view.rule,
    ...finding.evidence.flatMap((item) => [item.path, item.detail ?? ''])
  ]
    .join('\n')
    .toLocaleLowerCase('pt-BR');
  return hay.includes(needle);
}

/** As regras presentes na análise, na ordem em que aparecem, com quantos achados cada uma tem. */
export function rulesOf(findings: readonly ArchitectureFinding[]): { code: string; label: string; count: number }[] {
  const counts = new Map<string, number>();
  for (const finding of findings) counts.set(finding.code, (counts.get(finding.code) ?? 0) + 1);
  return [...counts].map(([code, count]) => ({ code, label: ruleLabel(code), count }));
}

/** Quantos arquivos diferentes aparecem na evidência dos achados. */
export function affectedFiles(findings: readonly ArchitectureFinding[]): number {
  return new Set(findings.flatMap((finding) => finding.evidence.map((item) => item.path))).size;
}

export const analysedProjects = (report: ProjectArchitecture['report']) =>
  report.dotnetProjects.length + report.frontends.length;
