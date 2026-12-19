import type { KnowledgeGraph } from '@/shared/schema';

import type { EvidenceView } from './run-workspace';

type ModuleDetail = NonNullable<KnowledgeGraph['module']>;

/** A raiz do projeto no mapa: os arquivos que não estão em nenhuma pasta de módulo. */
const MODULE_ROOT = '.';

export type DependencyRelation = 'imports' | 'uses' | 'tests';

const RELATIONS: readonly string[] = ['imports', 'uses', 'tests'];

export interface DependencyNeighbor {
  /** O caminho do arquivo vizinho, ou o módulo quando o mapa só diz de que módulo vem a relação. */
  label: string;
  scope: 'file' | 'module';
  relation: DependencyRelation;
}

/**
 * - `read`: o arquivo está no recorte que o mapa trouxe e as relações abaixo são as que ele registra (podem ser nenhuma);
 * - `outsideCut`: o módulo é grande e o mapa só traz os arquivos de maior grau; este ficou de fora, então nada se sabe das relações dele;
 * - `unmapped`: a linguagem do arquivo não tem extrator, então o mapa não vê relação nenhuma dele;
 * - `noModule`: nenhum módulo do mapa contém o caminho.
 */
export type DependencyStatus = 'read' | 'outsideCut' | 'unmapped' | 'noModule';

export interface FileDependencies {
  path: string;
  module: string | null;
  status: DependencyStatus;
  /** Quem depende do arquivo (inclui os testes dele). */
  dependents: DependencyNeighbor[];
  /** Do que o arquivo depende. */
  dependencies: DependencyNeighbor[];
}

/**
 * Os arquivos do projeto que o impacto técnico cita, sem repetir. Referências (`@reference/...`) e outros documentos virtuais
 * não são arquivos do projeto e não estão no mapa.
 */
export function impactFilePaths(evidence: readonly EvidenceView[]): string[] {
  const paths = evidence
    .filter((item) => item.citedByImpact && !item.filePath.startsWith('@'))
    .map((item) => item.filePath);
  return [...new Set(paths)];
}

/** O módulo mais específico do mapa que contém o caminho: o de maior prefixo, ou a raiz para arquivo sem pasta. */
export function moduleOf(path: string, moduleIds: readonly string[]): string | null {
  const prefixes = moduleIds.filter((id) => id !== MODULE_ROOT && path.startsWith(`${id}/`));
  if (prefixes.length > 0) return prefixes.reduce((best, id) => (id.length > best.length ? id : best));
  return !path.includes('/') && moduleIds.includes(MODULE_ROOT) ? MODULE_ROOT : null;
}

const isRelation = (kind: string): kind is DependencyRelation => RELATIONS.includes(kind);

/**
 * As relações de cada arquivo citado, lidas do mapa do projeto: dentro do módulo, pelos pares de arquivos; para fora, pelo módulo do
 * outro lado. Nada é deduzido: o que o mapa não traz fica dito como tal, nunca como "sem dependências".
 */
export function buildFileDependencies(
  paths: readonly string[],
  moduleIds: readonly string[],
  details: ReadonlyMap<string, ModuleDetail>
): FileDependencies[] {
  return paths.map((path) => {
    const module = moduleOf(path, moduleIds);
    const detail = module === null ? undefined : details.get(module);
    const file = detail?.files.find((item) => item.path === path);
    const empty = { path, module, dependents: [], dependencies: [] };
    if (module === null || detail === undefined) return { ...empty, status: 'noModule' };
    if (!file) return { ...empty, status: 'outsideCut' };
    if (file.unmapped) return { ...empty, status: 'unmapped' };

    const dependents: DependencyNeighbor[] = [];
    const dependencies: DependencyNeighbor[] = [];
    for (const link of detail.links) {
      if (!isRelation(link.kind)) continue;
      if (link.target === path) dependents.push({ label: link.source, scope: 'file', relation: link.kind });
      if (link.source === path) dependencies.push({ label: link.target, scope: 'file', relation: link.kind });
    }
    for (const link of detail.external) {
      if (link.file !== path || !isRelation(link.kind)) continue;
      const neighbor: DependencyNeighbor = { label: link.module, scope: 'module', relation: link.kind };
      (link.direction === 'out' ? dependencies : dependents).push(neighbor);
    }
    return { path, module, status: 'read', dependents, dependencies };
  });
}

export const RELATION_VERB: Record<DependencyRelation, string> = {
  imports: 'importa',
  uses: 'usa',
  tests: 'testa'
};
