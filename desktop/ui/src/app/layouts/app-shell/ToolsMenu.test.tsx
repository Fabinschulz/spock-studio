import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { beforeEach, describe, expect, it } from 'vitest';

import { ToolsMenu } from './ToolsMenu';

function renderMenu() {
  return render(
    <MemoryRouter>
      <ToolsMenu />
    </MemoryRouter>
  );
}

beforeEach(() => {
  window.localStorage.clear();
});

describe('ToolsMenu', () => {
  it('começa só com o botão: nenhuma ferramenta vem fixada na barra', () => {
    renderMenu();

    expect(screen.getByRole('button', { name: 'Ferramentas' })).toBeInTheDocument();
    expect(screen.queryByRole('list', { name: 'Ferramentas fixadas' })).not.toBeInTheDocument();
  });

  it('lista as ferramentas como links, com um interruptor para fixar cada uma', async () => {
    renderMenu();
    await userEvent.click(screen.getByRole('button', { name: 'Ferramentas' }));
    const menu = screen.getByRole('dialog', { name: 'Ferramentas' });

    expect(within(menu).getByText('Fixe suas ferramentas na barra')).toBeInTheDocument();
    expect(within(menu).getByRole('link', { name: /Execuções/ })).toHaveAttribute('href', '/execucoes');
    expect(within(menu).getByRole('button', { name: 'Fixar Execuções na barra' })).toHaveAttribute(
      'aria-pressed',
      'false'
    );
  });

  it('fixar põe a ferramenta na barra, e desafixar tira', async () => {
    renderMenu();
    await userEvent.click(screen.getByRole('button', { name: 'Ferramentas' }));

    await userEvent.click(screen.getByRole('button', { name: 'Fixar Rotinas na barra' }));
    const pinned = screen.getByRole('list', { name: 'Ferramentas fixadas' });
    expect(within(pinned).getByRole('link', { name: 'Rotinas' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Fixar Rotinas na barra' })).toHaveAttribute('aria-pressed', 'true');

    await userEvent.click(screen.getByRole('button', { name: 'Fixar Rotinas na barra' }));
    expect(screen.queryByRole('list', { name: 'Ferramentas fixadas' })).not.toBeInTheDocument();
  });

  it('abrir uma ferramenta fecha o menu; Esc também', async () => {
    renderMenu();
    await userEvent.click(screen.getByRole('button', { name: 'Ferramentas' }));
    await userEvent.click(screen.getByRole('link', { name: /Execuções/ }));
    expect(screen.queryByRole('dialog', { name: 'Ferramentas' })).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Ferramentas' }));
    await userEvent.keyboard('{Escape}');
    expect(screen.queryByRole('dialog', { name: 'Ferramentas' })).not.toBeInTheDocument();
  });
});
