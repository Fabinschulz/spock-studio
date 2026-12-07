import { useId, useRef, useState, type KeyboardEvent, type MouseEvent } from 'react';

import styles from './TreeView.module.scss';

export interface TreeNode {
  id: string;
  label: string;
  /** Uma linha de apoio ao lado do nome (tipo da coluna, contagem): só quando é real. */
  detail?: string;
  /** Texto que só o leitor de tela recebe, para o que a forma mostra sem dizer (chave primária, pronto). */
  srDetail?: string;
  mono?: boolean;
  /** Ponto de estado (pronto ou incompleto) ou o selo de chave primária. */
  marker?: 'ready' | 'incomplete' | 'key';
  title?: string;
  /** O nome do grupo de filhos, anunciado ao entrar nele. */
  groupLabel?: string;
  children?: readonly TreeNode[];
  /** Tem filhos que ainda não foram lidos: mostra a seta, e abrir avisa quem os lê. */
  lazy?: boolean;
  defaultOpen?: boolean;
  selected?: boolean;
  /** Ativar (clique, Enter) abre o nó, além de chamar `onActivate`. */
  expandOnActivate?: boolean;
  /** O que ativar faz. Sem ela, ativar só abre ou fecha o nó. */
  onActivate?: () => void;
  onToggle?: (open: boolean) => void;
}

export interface TreeViewProps {
  label: string;
  nodes: readonly TreeNode[];
}

interface FlatNode {
  node: TreeNode;
  domId: string;
  level: number;
  parent: FlatNode | null;
  size: number;
  position: number;
}

const hasChildren = (node: TreeNode) => (node.children?.length ?? 0) > 0;
const canOpen = (node: TreeNode) => hasChildren(node) || node.lazy === true;

/**
 * Uma árvore navegável como a de um cliente de banco: setas abrem e fecham, o clique ativa e a seta do lado só alterna.
 * Segue o padrão ARIA de `tree`: um só item no Tab (o que tem o foco), Cima e Baixo andam pelos visíveis, Direita abre ou
 * entra, Esquerda fecha ou sobe, Início e Fim vão às pontas, Enter ou Espaço ativam. A abertura de cada nó é da árvore;
 * quem a usa só diz o que é aberto de saída (`defaultOpen`) e é avisado quando um nó abre (`onToggle`).
 */
export function TreeView({ label, nodes }: TreeViewProps) {
  const treeId = useId();
  const treeRef = useRef<HTMLUListElement>(null);
  const [overrides, setOverrides] = useState<ReadonlyMap<string, boolean>>(new Map());
  const [focusId, setFocusId] = useState<string | null>(null);

  const isOpen = (node: TreeNode) => overrides.get(node.id) ?? node.defaultOpen ?? false;

  const visible: FlatNode[] = [];
  const byNode = new Map<TreeNode, FlatNode>();
  let sequence = 0;
  const walk = (list: readonly TreeNode[], level: number, parent: FlatNode | null) => {
    list.forEach((node, index) => {
      const flat: FlatNode = {
        node,
        domId: `${treeId}-n${sequence++}`,
        level,
        parent,
        size: list.length,
        position: index + 1
      };
      visible.push(flat);
      byNode.set(node, flat);
      if (isOpen(node) && hasChildren(node)) walk(node.children ?? [], level + 1, flat);
    });
  };
  walk(nodes, 1, null);

  const tabStop = (visible.find((item) => item.node.id === focusId) ?? visible.find((item) => item.node.selected))?.node
    .id;
  const stop = tabStop ?? visible[0]?.node.id;

  const setOpen = (node: TreeNode, open: boolean, notify = true) => {
    setOverrides((current) => new Map(current).set(node.id, open));
    if (notify) node.onToggle?.(open);
  };

  const activate = (node: TreeNode) => {
    if (node.onActivate) {
      node.onActivate();
      // Quem ativa já agiu: abrir junto não chama `onToggle` de novo.
      if (node.expandOnActivate && canOpen(node) && !isOpen(node)) setOpen(node, true, false);
    } else if (canOpen(node)) {
      setOpen(node, !isOpen(node));
    }
  };

  const focusNode = (target: FlatNode | undefined) => {
    if (!target) return;
    setFocusId(target.node.id);
    treeRef.current?.querySelector<HTMLElement>(`[id="${target.domId}"]`)?.focus();
  };

  const onKeyDown = (event: KeyboardEvent<HTMLLIElement>, item: FlatNode) => {
    // O evento sobe pelos itens aninhados: só o item que tem o foco responde.
    if (event.target !== event.currentTarget) return;
    const index = visible.indexOf(item);
    const { node } = item;
    switch (event.key) {
      case 'ArrowDown':
        focusNode(visible[index + 1]);
        break;
      case 'ArrowUp':
        focusNode(visible[index - 1]);
        break;
      case 'Home':
        focusNode(visible[0]);
        break;
      case 'End':
        focusNode(visible[visible.length - 1]);
        break;
      case 'ArrowRight':
        if (canOpen(node) && !isOpen(node)) setOpen(node, true);
        else if (isOpen(node)) focusNode(visible[index + 1]);
        break;
      case 'ArrowLeft':
        if (isOpen(node) && canOpen(node)) setOpen(node, false);
        else focusNode(item.parent ?? undefined);
        break;
      case 'Enter':
      case ' ':
        activate(node);
        break;
      default:
        return;
    }
    event.preventDefault();
  };

  const onClick = (event: MouseEvent<HTMLLIElement>, item: FlatNode) => {
    // Um clique num filho sobe até os itens de cima: só o item mais fundo, o que foi clicado, age.
    if ((event.target as HTMLElement).closest('[role="treeitem"]') !== event.currentTarget) return;
    setFocusId(item.node.id);
    activate(item.node);
  };

  const renderList = (list: readonly TreeNode[], role: 'tree' | 'group', groupLabel?: string) => {
    return (
      <ul
        ref={role === 'tree' ? treeRef : undefined}
        role={role}
        aria-label={role === 'tree' ? label : groupLabel}
        className={role === 'tree' ? styles.tree : styles.group}
      >
        {list.map((node) => renderItem(byNode.get(node)))}
      </ul>
    );
  };

  const renderItem = (item: FlatNode | undefined) => {
    if (!item) return null;
    const { node, domId, level } = item;
    const open = isOpen(node);
    const expandable = canOpen(node);
    // WCAG 2.5.3: o nome tem de conter o texto que se vê, senão quem dita "clicar em loja PostgreSQL" não acerta o item.
    const labelledBy = node.detail ? `${domId}-label ${domId}-detail` : `${domId}-label`;
    const describedBy = node.srDetail ? `${domId}-sr` : undefined;
    return (
      // O foco e o teclado ficam no item, como o padrão ARIA pede; o clique do ponteiro usa o mesmo caminho.
      <li
        key={node.id}
        id={domId}
        role="treeitem"
        className={styles.item}
        tabIndex={node.id === stop ? 0 : -1}
        aria-labelledby={labelledBy}
        aria-describedby={describedBy}
        aria-level={level}
        aria-setsize={item.size}
        aria-posinset={item.position}
        aria-expanded={expandable ? open : undefined}
        aria-selected={node.selected ?? false}
        title={node.title}
        onClick={(event) => onClick(event, item)}
        onKeyDown={(event) => onKeyDown(event, item)}
      >
        <div className={styles.row} style={{ paddingInlineStart: `calc(var(--space-2) + ${level - 1} * 0.875rem)` }}>
          <span
            className={styles.chevron}
            data-open={expandable && open ? 'true' : undefined}
            data-visible={expandable ? 'true' : undefined}
            aria-hidden="true"
            onClick={(event) => {
              if (!expandable) return;
              event.stopPropagation();
              setFocusId(node.id);
              setOpen(node, !open);
            }}
          />
          {node.marker === 'ready' || node.marker === 'incomplete' ? (
            <span className={styles.dot} data-state={node.marker} aria-hidden="true" />
          ) : null}
          {node.marker === 'key' ? (
            <span className={styles.key} aria-hidden="true">
              PK
            </span>
          ) : null}
          <span id={`${domId}-label`} className={styles.label} data-mono={node.mono ? 'true' : undefined}>
            {node.label}
          </span>
          {node.detail ? (
            <span id={`${domId}-detail`} className={styles.detail}>
              {node.detail}
            </span>
          ) : null}
          {node.srDetail ? (
            <span id={`${domId}-sr`} className="visually-hidden">
              {node.srDetail}
            </span>
          ) : null}
        </div>
        {open && hasChildren(node) ? renderList(node.children ?? [], 'group', node.groupLabel) : null}
      </li>
    );
  };

  return renderList(nodes, 'tree');
}
