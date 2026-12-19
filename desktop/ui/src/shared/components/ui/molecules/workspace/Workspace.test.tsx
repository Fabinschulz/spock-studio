import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { AppProviders } from '@/shared/components/providers';
import { expectNoA11yViolations } from '@/test/a11y';

import { PageTrailProvider } from '../page-header';
import { PageTabsProvider } from '../page-tabs';
import { WorkspaceStatusLine } from '../workspace-status-line';
import { Workspace } from './Workspace';

beforeEach(() => window.localStorage.clear());

function renderWorkspace() {
  return render(
    <AppProviders>
      <MemoryRouter>
        <PageTrailProvider value={[{ label: 'Projeto', to: '/projeto' }, { label: 'Banco de dados' }]}>
          <Workspace
            title="Banco de dados"
            meta="2 conexões"
            actions={<button type="button">Nova</button>}
            sidebar={<p>Lista de conexões</p>}
            sidebarLabel="Conexões"
            panelKey="teste"
          >
            <p>Área central</p>
          </Workspace>
        </PageTrailProvider>
      </MemoryRouter>
    </AppProviders>
  );
}

describe('Workspace · intro', () => {
  it('mostra a descrição e o Como funciona quando passados', () => {
    render(
      <AppProviders>
        <MemoryRouter>
          <PageTrailProvider value={[{ label: 'Gestão' }]}>
            <Workspace
              title="Andamento"
              description="Resumo do projeto."
              details="Visão geral, entregas e riscos."
              panelKey="intro"
            >
              <p>Área central</p>
            </Workspace>
          </PageTrailProvider>
        </MemoryRouter>
      </AppProviders>
    );

    expect(screen.getByText('Resumo do projeto.')).toBeInTheDocument();
    expect(screen.getByText('Como funciona')).toBeInTheDocument();
  });
});

describe('Workspace · trilha', () => {
  it('leva na trilha só os níveis acima da tela, sem repetir o nível que o shell manda com o nome dela', () => {
    render(
      <AppProviders>
        <MemoryRouter>
          <PageTrailProvider
            value={[
              { label: 'Projeto', to: '/projeto' },
              { label: 'Regras e assistentes', to: '/projeto/harness' },
              { label: 'Estado e revisões' }
            ]}
          >
            <Workspace title="Regras e assistentes" sidebar={<p>Áreas</p>} panelKey="trilha">
              <p>Área central</p>
            </Workspace>
          </PageTrailProvider>
        </MemoryRouter>
      </AppProviders>
    );

    const trail = screen.getByRole('navigation', { name: 'Trilha de navegação' });
    expect(
      within(trail)
        .getAllByRole('listitem')
        .map((item) => item.textContent)
    ).toEqual(['Projeto']);
  });

  it('diz a área escolhida logo depois do título e mantém os níveis acima como link', () => {
    render(
      <AppProviders>
        <MemoryRouter>
          <PageTrailProvider
            value={[
              { label: 'Engenharia', to: '/projeto' },
              { label: 'Arquitetura', to: '/projeto/arquitetura' }
            ]}
          >
            <Workspace title="Arquitetura" section="Análise do Spock" sidebar={<p>Áreas</p>} panelKey="trilha-area">
              <p>Área central</p>
            </Workspace>
          </PageTrailProvider>
        </MemoryRouter>
      </AppProviders>
    );

    const trail = screen.getByRole('navigation', { name: 'Trilha de navegação' });
    expect(within(trail).getByRole('link', { name: 'Engenharia' })).toHaveAttribute('href', '/projeto');
    expect(screen.getByRole('heading', { level: 1, name: 'Arquitetura' })).toBeVisible();
    expect(screen.getByText('Análise do Spock')).toBeVisible();
  });
});

describe('Workspace · área escolhida', () => {
  it('diz a área escolhida depois do título, sem mudar o título', () => {
    render(
      <AppProviders>
        <MemoryRouter>
          <Workspace title="Conhecimento" section="Busca" sidebar={<p>Áreas</p>} panelKey="area">
            <p>Área central</p>
          </Workspace>
        </MemoryRouter>
      </AppProviders>
    );

    expect(screen.getByRole('heading', { level: 1, name: 'Conhecimento' })).toBeVisible();
    expect(screen.getByText('Busca')).toBeVisible();
  });
});

describe('Workspace · estado e abas do item de menu', () => {
  it('mostra a linha de estado sob o título, dentro do cabeçalho', () => {
    render(
      <AppProviders>
        <MemoryRouter>
          <Workspace
            title="Conhecimento"
            status={<WorkspaceStatusLine state="ready">12 arquivos no índice</WorkspaceStatusLine>}
            panelKey="estado"
          >
            <p>Área central</p>
          </Workspace>
        </MemoryRouter>
      </AppProviders>
    );

    const title = screen.getByRole('heading', { level: 1, name: 'Conhecimento' });
    expect(title.closest('header')).toHaveTextContent('Conhecimento');
    expect(screen.getByText('12 arquivos no índice').compareDocumentPosition(title)).toBe(
      Node.DOCUMENT_POSITION_PRECEDING
    );
  });

  it('mostra no cabeçalho as telas que o item do menu reúne, como as telas de página', () => {
    render(
      <AppProviders>
        <MemoryRouter initialEntries={['/projeto/harness']}>
          <PageTabsProvider
            value={{
              label: 'Regras e assistentes',
              tabs: [
                { label: 'Estado e revisões', to: '/projeto/harness' },
                { label: 'Configurar', to: '/configurar' }
              ]
            }}
          >
            <Workspace title="Regras e assistentes" panelKey="abas">
              <p>Área central</p>
            </Workspace>
          </PageTabsProvider>
        </MemoryRouter>
      </AppProviders>
    );

    const tabs = screen.getByRole('navigation', { name: 'Seções de Regras e assistentes' });
    expect(within(tabs).getByRole('link', { name: 'Estado e revisões' })).toHaveAttribute('aria-current', 'page');
    expect(within(tabs).getByRole('link', { name: 'Configurar' })).toHaveAttribute('href', '/configurar');
  });

  it('item de menu com uma tela só não ganha faixa de abas', () => {
    render(
      <AppProviders>
        <MemoryRouter>
          <PageTabsProvider
            value={{ label: 'Conhecimento', tabs: [{ label: 'Conhecimento', to: '/projeto/conhecimento' }] }}
          >
            <Workspace title="Conhecimento" panelKey="sem-abas">
              <p>Área central</p>
            </Workspace>
          </PageTabsProvider>
        </MemoryRouter>
      </AppProviders>
    );

    expect(screen.queryByRole('navigation', { name: /Seções de/ })).not.toBeInTheDocument();
  });
});

describe('Workspace', () => {
  it('mostra o título, a trilha dos níveis acima, as ações, a lista e a área central', () => {
    renderWorkspace();

    expect(screen.getByRole('heading', { level: 1, name: 'Banco de dados' })).toBeVisible();
    expect(screen.getByRole('link', { name: 'Projeto' })).toBeVisible();
    expect(screen.getByText('2 conexões')).toBeVisible();
    expect(screen.getByRole('button', { name: 'Nova' })).toBeVisible();
    expect(screen.getByRole('complementary', { name: 'Conexões' })).toHaveTextContent('Lista de conexões');
    expect(screen.getByText('Área central')).toBeVisible();
  });

  it('esconde e mostra a lista pelo botão, que diz o estado, e lembra a escolha', async () => {
    const user = userEvent.setup();
    const first = renderWorkspace();

    await user.click(screen.getByRole('button', { name: 'Esconder conexões' }));
    expect(screen.queryByRole('complementary', { name: 'Conexões' })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Mostrar conexões' })).toHaveAttribute('aria-expanded', 'false');
    first.unmount();

    renderWorkspace();
    expect(screen.queryByRole('complementary', { name: 'Conexões' })).not.toBeInTheDocument();
  });

  it('a largura da lista se ajusta pelo teclado, na divisória', async () => {
    const user = userEvent.setup();
    renderWorkspace();
    const splitter = screen.getByRole('separator', { name: 'Largura de conexões' });
    const before = Number(splitter.getAttribute('aria-valuenow'));

    splitter.focus();
    await user.keyboard('{ArrowRight}');

    expect(Number(splitter.getAttribute('aria-valuenow'))).toBeGreaterThan(before);
  });

  it('sem lista, não há botão nem região lateral', () => {
    render(
      <AppProviders>
        <MemoryRouter>
          <Workspace title="Sem lista" panelKey="teste-2">
            <p>Só o centro</p>
          </Workspace>
        </MemoryRouter>
      </AppProviders>
    );

    expect(screen.queryByRole('complementary')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /mostrar|esconder/i })).not.toBeInTheDocument();
  });

  describe('em janela estreita', () => {
    beforeEach(() => {
      vi.stubGlobal('matchMedia', (query: string) => ({
        matches: true,
        media: query,
        onchange: null,
        addEventListener: () => undefined,
        removeEventListener: () => undefined,
        addListener: () => undefined,
        removeListener: () => undefined,
        dispatchEvent: () => false
      }));
    });
    afterEach(() => vi.unstubAllGlobals());

    it('a lista começa escondida, abre por cima e fecha ao escolher um item ou com o Esc', async () => {
      const user = userEvent.setup();
      render(
        <AppProviders>
          <MemoryRouter>
            <Workspace
              title="Estreita"
              sidebar={<button type="button">Abrir loja</button>}
              sidebarLabel="Conexões"
              panelKey="teste-3"
            >
              <p>Área central</p>
            </Workspace>
          </MemoryRouter>
        </AppProviders>
      );
      expect(screen.queryByRole('complementary', { name: 'Conexões' })).not.toBeInTheDocument();

      await user.click(screen.getByRole('button', { name: 'Mostrar conexões' }));
      await user.click(
        within(screen.getByRole('complementary', { name: 'Conexões' })).getByRole('button', { name: 'Abrir loja' })
      );
      expect(screen.queryByRole('complementary', { name: 'Conexões' })).not.toBeInTheDocument();

      await user.click(screen.getByRole('button', { name: 'Mostrar conexões' }));
      await user.tab();
      await user.keyboard('{Escape}');
      expect(screen.queryByRole('complementary', { name: 'Conexões' })).not.toBeInTheDocument();
    });
  });

  it('não tem violações de acessibilidade', async () => {
    const { container } = renderWorkspace();
    await expectNoA11yViolations(container);
  });
});
