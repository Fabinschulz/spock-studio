import { TreeView, type TreeNode } from '@/shared/components';

import type { BrainIndex } from '../../domain/brain/brain-graph';
import { BRAIN_CATEGORIES, PROJECT_NODE_ID, type BrainCategory, type BrainNode } from '../../domain/brain/brain-model';
import { CATEGORY_PLURAL, filesText } from '../../domain/brain/brain-text';

export interface OutlineActions {
  select: (id: string) => void;
  open: (moduleId: string) => void;
  close: (moduleId: string) => void;
}

interface OutlineProps extends OutlineActions {
  index: BrainIndex;
  /** Os nós que a busca e os filtros deixam ver; o resto some da lista. */
  visible: ReadonlySet<string>;
  selectedId: string | null;
  /** Há busca ou filtro: os grupos já abrem com o que passou. */
  narrowed: boolean;
  /** Os módulos cujos arquivos estão sendo lidos. */
  opening: ReadonlySet<string>;
  /** Sem commit no período do mapa: seguem na lista, ditos como tal. */
  faded?: ReadonlySet<string> | null;
}

const GROUPS: readonly BrainCategory[] = BRAIN_CATEGORIES.filter(
  (category) => category !== 'project' && category !== 'file'
);

const QUIET = 'Sem commit no período escolhido.';

const moduleIdOf = (node: BrainNode) => node.id.slice('module:'.length);

function marker(node: BrainNode): Pick<TreeNode, 'marker' | 'srDetail'> {
  if (node.outdated) return { marker: 'incomplete', srDetail: 'Desatualizado.' };
  if (node.gaps.length > 0) return { marker: 'incomplete', srDetail: 'Tem lacuna conhecida.' };
  return {};
}

/**
 * A mesma exploração do Brain como lista: projeto, domínios, módulos e arquivos. É a visão para leitor de tela, para quem
 * prefere menos movimento e para a máquina sem aceleração gráfica, e faz tudo o que o mapa faz: buscar, filtrar, abrir e
 * recolher módulo, selecionar e ver o painel.
 */
export function BrainOutline({
  index,
  visible,
  selectedId,
  narrowed,
  opening,
  faded = null,
  select,
  open,
  close
}: OutlineProps) {
  const leaf = (node: BrainNode): TreeNode => {
    const quiet = faded?.has(node.id) ?? false;
    const mark = marker(node);
    return {
      id: node.id,
      label: node.label,
      detail: node.category === 'file' ? undefined : (node.detail ?? undefined),
      title: node.category === 'file' ? (node.detail ?? undefined) : undefined,
      mono: node.category === 'file',
      selected: node.id === selectedId,
      onActivate: () => select(node.id),
      ...mark,
      srDetail: quiet ? [mark.srDetail, QUIET].filter(Boolean).join(' ') : mark.srDetail
    };
  };

  const moduleNode = (node: BrainNode): TreeNode => {
    const files = (index.children.get(node.id) ?? []).filter((child) => visible.has(child.id));
    const details = node.module;
    const loaded = details?.loaded ?? false;
    const more = details && loaded ? details.members - details.shown : 0;
    const id = moduleIdOf(node);
    return {
      ...leaf(node),
      detail: opening.has(node.id)
        ? 'abrindo…'
        : faded?.has(node.id)
          ? [node.detail, 'sem commit no período'].filter(Boolean).join(' · ')
          : (node.detail ?? undefined),
      lazy: !loaded && (details?.members ?? 0) > 0,
      defaultOpen: narrowed && files.length > 0,
      groupLabel: `Arquivos de ${node.label}`,
      children: [
        ...files.map(leaf),
        ...(more > 0 && !narrowed
          ? [{ id: `more:${node.id}`, label: `e mais ${filesText(more)}`, detail: 'os de menor grau' }]
          : [])
      ],
      expandOnActivate: true,
      onActivate: () => {
        select(node.id);
        if (!loaded) open(id);
      },
      onToggle: (isOpen) => (isOpen ? open(id) : close(id))
    };
  };

  const groups = GROUPS.flatMap((category): TreeNode[] => {
    const members = (index.graph.nodes as readonly BrainNode[]).filter(
      (node) => node.category === category && visible.has(node.id)
    );
    if (members.length === 0) return [];
    return [
      {
        id: `group:${category}`,
        label: CATEGORY_PLURAL[category],
        detail: String(members.length),
        groupLabel: CATEGORY_PLURAL[category],
        defaultOpen: category === 'module' || narrowed,
        children: members.map((node) => (category === 'module' ? moduleNode(node) : leaf(node)))
      }
    ];
  });

  const project = index.byId.get(PROJECT_NODE_ID);
  if (!project) return null;
  const root: TreeNode = { ...leaf(project), defaultOpen: true, groupLabel: project.label, children: groups };
  return <TreeView label="Mapa do projeto, como lista" nodes={[root]} />;
}
