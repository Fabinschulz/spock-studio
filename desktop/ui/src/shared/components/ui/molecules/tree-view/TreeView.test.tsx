import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';

import { expectNoA11yViolations } from '@/test/a11y';

import { TreeView, type TreeNode } from './TreeView';

function tree(overrides: { onActivate?: () => void; onToggle?: (open: boolean) => void } = {}): TreeNode[] {
  return [
    {
      id: 'db',
      label: 'loja',
      detail: 'PostgreSQL',
      marker: 'ready',
      srDetail: 'Pronto',
      defaultOpen: true,
      groupLabel: 'Tabelas de loja',
      children: [
        {
          id: 'clientes',
          label: 'clientes',
          title: 'Ver as primeiras linhas de clientes',
          onActivate: overrides.onActivate,
          children: [
            {
              id: 'clientes.id',
              label: 'id',
              marker: 'key',
              srDetail: 'chave primária',
              detail: 'integer'
            }
          ]
        },
        { id: 'pedidos', label: 'pedidos' }
      ]
    },
    { id: 'outro', label: 'estoque', lazy: true, onToggle: overrides.onToggle }
  ];
}

// O nome de um item com apoio visível é "rótulo apoio" (WCAG 2.5.3): o texto do rótulo abre o nome.
const item = (name: string) => screen.getByRole('treeitem', { name: new RegExp(`^${name}( |$)`) });

describe('TreeView', () => {
  it('é uma árvore nomeada, com nível, posição e estado de abertura em cada item', () => {
    render(<TreeView label="Conexões" nodes={tree()} />);

    expect(screen.getByRole('tree', { name: 'Conexões' })).toBeVisible();
    expect(item('loja')).toHaveAttribute('aria-level', '1');
    expect(item('loja')).toHaveAttribute('aria-expanded', 'true');
    expect(item('clientes')).toHaveAttribute('aria-level', '2');
    expect(item('clientes')).toHaveAttribute('aria-posinset', '1');
    expect(item('clientes')).toHaveAttribute('aria-setsize', '2');
    expect(item('clientes')).toHaveAttribute('aria-expanded', 'false');
    expect(item('pedidos')).not.toHaveAttribute('aria-expanded');
    expect(screen.getByRole('group', { name: 'Tabelas de loja' })).toBeVisible();
    // Só o que está aberto existe na árvore.
    expect(screen.queryByRole('treeitem', { name: 'id' })).not.toBeInTheDocument();
  });

  it('o nome do item traz o rótulo e o apoio que se veem; o que só o leitor recebe vai como descrição', () => {
    render(<TreeView label="Conexões" nodes={tree()} />);

    expect(item('loja')).toHaveAccessibleName('loja PostgreSQL');
    expect(item('loja')).toHaveAccessibleDescription('Pronto');
    // Sem apoio visível, o nome é só o rótulo e não há descrição.
    expect(item('pedidos')).toHaveAccessibleName('pedidos');
    expect(item('pedidos')).not.toHaveAccessibleDescription();
  });

  it('um item cujo apoio é só para o leitor de tela não leva esse texto no nome', () => {
    render(<TreeView label="Conexões" nodes={[{ id: 'k', label: 'chave', srDetail: 'chave primária' }]} />);

    expect(item('chave')).toHaveAccessibleName('chave');
    expect(item('chave')).toHaveAccessibleDescription('chave primária');
  });

  it('só um item está no Tab, e ele anda com as setas', async () => {
    const user = userEvent.setup();
    render(<TreeView label="Conexões" nodes={tree()} />);

    expect(screen.getAllByRole('treeitem').filter((node) => node.tabIndex === 0)).toHaveLength(1);
    item('loja').focus();
    await user.keyboard('{ArrowDown}');
    expect(item('clientes')).toHaveFocus();
    await user.keyboard('{ArrowDown}{ArrowDown}');
    expect(item('estoque')).toHaveFocus();
    await user.keyboard('{Home}');
    expect(item('loja')).toHaveFocus();
    await user.keyboard('{End}');
    expect(item('estoque')).toHaveFocus();
    await user.keyboard('{ArrowUp}');
    expect(item('pedidos')).toHaveFocus();
  });

  it('Direita abre e entra, Esquerda fecha e sobe', async () => {
    const user = userEvent.setup();
    render(<TreeView label="Conexões" nodes={tree()} />);
    item('clientes').focus();

    await user.keyboard('{ArrowRight}');
    expect(item('clientes')).toHaveAttribute('aria-expanded', 'true');
    expect(item('clientes')).toHaveFocus();
    await user.keyboard('{ArrowRight}');
    expect(item('id')).toHaveFocus();
    expect(item('id')).toHaveAttribute('aria-level', '3');

    await user.keyboard('{ArrowLeft}');
    expect(item('clientes')).toHaveFocus();
    await user.keyboard('{ArrowLeft}');
    expect(item('clientes')).toHaveAttribute('aria-expanded', 'false');
    await user.keyboard('{ArrowLeft}');
    expect(item('loja')).toHaveFocus();
  });

  it('Enter e clique ativam o item sem abrir o que tem filhos; a seta do lado só abre', async () => {
    const user = userEvent.setup();
    const onActivate = vi.fn();
    render(<TreeView label="Conexões" nodes={tree({ onActivate })} />);

    await user.click(item('clientes'));
    expect(onActivate).toHaveBeenCalledTimes(1);
    expect(item('clientes')).toHaveAttribute('aria-expanded', 'false');

    item('clientes').focus();
    await user.keyboard('{Enter}');
    expect(onActivate).toHaveBeenCalledTimes(2);

    const arrow = item('clientes').querySelector('span[aria-hidden="true"]');
    await user.click(arrow as Element);
    expect(onActivate).toHaveBeenCalledTimes(2);
    expect(item('clientes')).toHaveAttribute('aria-expanded', 'true');
  });

  it('um item sem ação alterna a abertura, e abrir um nó com filhos por ler avisa quem os lê', async () => {
    const user = userEvent.setup();
    const onToggle = vi.fn();
    render(<TreeView label="Conexões" nodes={tree({ onToggle })} />);

    await user.click(item('loja'));
    expect(item('loja')).toHaveAttribute('aria-expanded', 'false');
    await user.click(item('loja'));
    expect(item('loja')).toHaveAttribute('aria-expanded', 'true');

    item('estoque').focus();
    await user.keyboard('{ArrowRight}');
    expect(onToggle).toHaveBeenCalledWith(true);
  });

  it('marca o item atual com aria-selected', () => {
    const nodes = tree();
    const selected = nodes.map((node) => (node.id === 'db' ? { ...node, selected: true } : node));
    render(<TreeView label="Conexões" nodes={selected} />);

    expect(item('loja')).toHaveAttribute('aria-selected', 'true');
    expect(item('estoque')).toHaveAttribute('aria-selected', 'false');
  });

  it('não tem violações de acessibilidade', async () => {
    const { container } = render(<TreeView label="Conexões" nodes={tree()} />);

    await expectNoA11yViolations(container);
  });
});
