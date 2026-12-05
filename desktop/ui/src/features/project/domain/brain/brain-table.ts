import { linksOf, type BrainIndex } from './brain-graph';
import type { BrainFileState, BrainNode } from './brain-model';

export type BrainRowStatus = 'ok' | 'outdated' | 'gap';

/** Uma linha da tabela: um nó do grafo, com o que a tela já sabe dele. Nada aqui é calculado fora do `BrainGraph`. */
export interface BrainRow {
  id: string;
  name: string;
  category: BrainNode['category'];
  /** O módulo que contém o nó; vazio para o que não é de nenhum módulo. */
  module: string;
  status: BrainRowStatus;
  /** Relações de código e âncoras, nos dois sentidos; a estrutura de pastas não conta. */
  relations: number;
  indexedAt: string | null;
  /** Só arquivo: o estado dele no índice. */
  indexing: BrainFileState | null;
}

export const STATUS_LABEL: Record<BrainRowStatus, string> = {
  ok: 'Em dia',
  outdated: 'Desatualizado',
  gap: 'Com lacuna'
};

export const INDEXING_LABEL: Record<BrainFileState, string> = {
  indexed: 'No índice',
  outdated: 'Mudou depois de indexado',
  pending: 'Ainda não indexado',
  // A listagem de estados é paginada: o arquivo que ficou fora dela não tem estado carregado, o que não quer dizer que não esteja no índice.
  unknown: 'Não verificado'
};

const statusOf = (node: BrainNode): BrainRowStatus =>
  node.outdated ? 'outdated' : node.gaps.length > 0 ? 'gap' : 'ok';

function moduleOf(index: BrainIndex, node: BrainNode): string {
  // Um módulo não está dentro de outro: repetir o nome dele nesta coluna só faria barulho.
  if (node.category === 'module') return '';
  const parent = node.parentId === null ? null : index.byId.get(node.parentId);
  return parent?.category === 'module' ? parent.label : '';
}

/** As linhas dos nós que passam na busca e nos filtros. O projeto fica de fora: é a raiz, não um item a procurar. */
export function brainRows(index: BrainIndex, matching: ReadonlySet<string>): BrainRow[] {
  return index.graph.nodes
    .filter((node) => node.category !== 'project' && matching.has(node.id))
    .map((node) => {
      const links = linksOf(index, node.id);
      return {
        id: node.id,
        name: node.label,
        category: node.category,
        module: moduleOf(index, node),
        status: statusOf(node),
        relations: [...links.in, ...links.out].filter((link) => link.edge.kind !== 'contains').length,
        indexedAt: node.indexedAt,
        indexing: node.file?.state ?? null
      };
    });
}
