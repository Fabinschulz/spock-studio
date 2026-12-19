import { act, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import type { ReactNode } from 'react';
import { MemoryRouter, useLocation } from 'react-router';
import timelineFixture from '@contracts/fixtures/timeline/timeline.json';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import {
  ProjectSelectionProvider,
  useProjectSelectionContext,
  type ProjectPickerPort
} from '@/features/project-selection';
import { beginEngineRequest } from '@/shared/api';
import { AppProviders, Page } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';
import { hubHandlers } from '@/test/fake-hub-engine';

import { saveUsageProfiles } from '@/shared/usage-profile';

import { AppShell } from './AppShell';
import { NavEntry } from './NavEntry';

const invoke = vi.fn();
const listen = vi.fn();
vi.mock('@tauri-apps/api/core', () => ({ invoke: (...args: unknown[]) => invoke(...args) }));
vi.mock('@tauri-apps/api/event', () => ({ listen: (...args: unknown[]) => listen(...args) }));

const project = { projectId: 'p-1', displayName: 'EmpregaNetAPI', displayPath: '~\\EmpregaNetAPI' };

/** O nome do item sem o resumo que o acompanha: o resumo é descrição, não parte do nome. */
const labelOf = (link: HTMLElement) =>
  Array.from(link.querySelectorAll('span')).find(
    (node) => !node.hasAttribute('aria-hidden') && node.childElementCount === 0
  )?.textContent;

/** Os itens à vista: o jsdom não esconde o conteúdo de um <details> fechado, então ele é descontado aqui. */
const shownLabels = (panel: HTMLElement) =>
  within(panel)
    .getAllByRole('link')
    .filter((link) => !link.closest('details:not([open])'))
    .map(labelOf);

function Pick() {
  const { pick } = useProjectSelectionContext();
  return (
    <button type="button" onClick={() => void pick()}>
      escolher
    </button>
  );
}

function Where() {
  return <p data-testid="where">{useLocation().pathname}</p>;
}

function renderShell(route = '/', page?: ReactNode) {
  return render(
    <AppProviders>
      <ProjectSelectionProvider picker={{ pick: vi.fn().mockResolvedValue(project) }}>
        <MemoryRouter initialEntries={[route]}>
          <AppShell>
            <Pick />
            <Where />
            <h1>Conteúdo</h1>
            {page}
          </AppShell>
        </MemoryRouter>
      </ProjectSelectionProvider>
    </AppProviders>
  );
}

const areas = () => screen.getByRole('navigation', { name: 'Navegação principal' });
const areaPanel = (name: string) => screen.getByRole('navigation', { name });
const queryAreaPanel = (name: string) => screen.queryByRole('navigation', { name });

/** O jsdom não tem `matchMedia`: aqui a janela "casa" só com as consultas pedidas. */
function narrowWindow(...queries: string[]) {
  window.matchMedia = ((query: string) => ({ matches: queries.includes(query) })) as typeof window.matchMedia;
}
const NARROW = '(max-width: 863.98px)';

beforeEach(() => {
  window.localStorage.clear();
  // A maior parte dos testes do shell exercita o painel da área; o padrão de produto é recolhido.
  window.localStorage.setItem('spock.rail', 'expanded');
  invoke.mockReset();
  listen.mockReset().mockResolvedValue(() => undefined);
});

afterEach(() => {
  delete (window as unknown as Record<string, unknown>).__TAURI_INTERNALS__;
  delete (window as unknown as Record<string, unknown>).matchMedia;
});

describe('AppShell · áreas', () => {
  it('a marca leva ao início e tem nome acessível, e o conteúdo fica no <main>', () => {
    renderShell();

    expect(screen.getByRole('link', { name: 'Spock Studio, página inicial' })).toHaveAttribute('href', '/');
    expect(within(screen.getByRole('main')).getByRole('heading', { name: 'Conteúdo' })).toBeInTheDocument();
  });

  it('a barra mostra só ícones, cada um com o nome da área como nome acessível; a atual fica marcada', () => {
    renderShell();
    const nav = areas();
    const links = within(nav).getAllByRole('link');

    expect(links.map((link) => link.getAttribute('aria-label'))).toEqual([
      'Home',
      'Inteligência',
      'Projetos',
      'Qualidade',
      'Conexões',
      'Configurações'
    ]);
    // Nenhum texto permanente: o nome vem na dica e no nome acessível.
    for (const link of links) {
      expect(link.textContent).toBe('');
      expect(link).toHaveAccessibleName(link.getAttribute('aria-label')!);
    }
    expect(within(nav).getByRole('link', { name: 'Home' })).toHaveAttribute('aria-current', 'page');
    expect(within(nav).getByRole('link', { name: 'Projetos' })).not.toHaveAttribute('aria-current');
    expect(within(nav).getByRole('link', { name: 'Projetos' })).toHaveAttribute('href', '/projeto');
    expect(within(nav).getByRole('link', { name: 'Qualidade' })).toHaveAttribute('href', '/qualidade/avaliacoes');
    expect(within(nav).getByRole('link', { name: 'Conexões' })).toHaveAttribute('href', '/conexoes');
    expect(within(nav).getByRole('link', { name: 'Inteligência' })).toHaveAttribute('href', '/conexoes/modelos');
    expect(within(nav).getByRole('link', { name: 'Configurações' })).toHaveAttribute('href', '/configuracoes/geral');
    // Domínio marcado no item (estrutura); ícones do menu ficam neutros, sem tinta por área.
    expect(within(nav).getByRole('link', { name: 'Home' }).closest('li')).toHaveAttribute('data-nav-accent', 'home');
    expect(within(nav).getByRole('link', { name: 'Qualidade' }).closest('li')).toHaveAttribute(
      'data-nav-accent',
      'quality'
    );
  });

  it('no início não há painel de área: a tela é toda da entrada de pedidos', () => {
    renderShell();

    expect(screen.getAllByRole('navigation')).toHaveLength(1);
    expect(screen.queryByRole('button', { name: 'Esconder menu' })).not.toBeInTheDocument();
  });

  it('dentro de uma área, a sidebar lista as telas dela e marca a atual', async () => {
    renderShell('/projeto');
    await userEvent.click(screen.getByRole('button', { name: 'escolher' }));
    const panel = areaPanel('Projetos');
    await within(panel).findByRole('link', { name: 'Resumo do projeto' });

    expect(within(panel).getAllByRole('link').map(labelOf)).toEqual([
      'Resumo do projeto',
      'Arquitetura',
      'Conhecimento',
      'Banco de dados',
      'Regras e assistentes',
      'Ciclo de engenharia',
      'Execuções',
      'Infraestrutura',
      'Histórico do projeto',
      'Portfólio',
      'Andamento',
      'Assistente',
      'Relatório'
    ]);
    for (const group of ['Entender o código', 'Preparar a IA', 'Entregar', 'Operar e acompanhar', 'Gestão']) {
      expect(within(panel).getByText(group)).toBeInTheDocument();
    }
    // O painel diz de qual projeto são as telas, sob o título da área.
    expect(within(panel).getByText('EmpregaNetAPI')).toBeInTheDocument();
    expect(within(panel).getByRole('link', { name: 'Resumo do projeto' })).toHaveAttribute('aria-current', 'page');
    expect(within(panel).getByRole('link', { name: 'Arquitetura' })).toHaveAccessibleDescription(
      'Avaliação e plano de modernização'
    );
    expect(within(panel).getByRole('link', { name: 'Arquitetura' })).toHaveAttribute('href', '/projeto/arquitetura');
    expect(within(areas()).getByRole('link', { name: 'Projetos' })).toHaveAttribute('aria-current', 'page');
  });

  it('sem projeto aberto, o painel das áreas que dependem dele avisa e leva à escolha; com projeto, o aviso sai', async () => {
    const user = userEvent.setup();
    renderShell('/projeto');
    const panel = areaPanel('Projetos');

    expect(within(panel).queryByText('EmpregaNetAPI')).not.toBeInTheDocument();
    expect(within(panel).getByText('Abra um projeto para liberar as telas que dependem dele.')).toBeInTheDocument();
    await user.click(within(panel).getByRole('button', { name: 'Abrir um projeto' }));
    expect(screen.getByRole('group', { name: 'Trocar de projeto' })).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'escolher' }));
    await waitFor(() =>
      expect(within(panel).queryByRole('button', { name: 'Abrir um projeto' })).not.toBeInTheDocument()
    );
    expect(within(panel).getByText('EmpregaNetAPI')).toBeInTheDocument();
  });

  describe('enquanto o último projeto é reaberto', () => {
    const recent = { id: 'r-1', displayName: 'EmpregaNetAPI', displayPath: '~\\EmpregaNetAPI', lastOpenedMs: 1 };
    const notice = () => within(areaPanel('Projetos')).queryByRole('button', { name: 'Abrir um projeto' });

    function renderRestoring(picker: ProjectPickerPort) {
      return render(
        <AppProviders>
          <ProjectSelectionProvider picker={picker} restoreLast>
            <MemoryRouter initialEntries={['/projeto']}>
              <AppShell>
                <h1>Conteúdo</h1>
              </AppShell>
            </MemoryRouter>
          </ProjectSelectionProvider>
        </AppProviders>
      );
    }

    it('o painel não pede para abrir um projeto: o aviso não aparece para sumir em seguida', async () => {
      let finish: (opened: typeof project) => void = () => undefined;
      const openRecent = vi.fn(() => new Promise<typeof project>((resolve) => (finish = resolve)));
      renderRestoring({
        pick: vi.fn(),
        recents: vi.fn().mockResolvedValue([{ ...recent, available: true }]),
        openRecent
      });

      expect(notice()).not.toBeInTheDocument();
      await waitFor(() => expect(openRecent).toHaveBeenCalled());
      expect(notice()).not.toBeInTheDocument();

      await act(async () => finish(project));
      expect(notice()).not.toBeInTheDocument();
      await waitFor(() => expect(within(areaPanel('Projetos')).getAllByRole('link')).toHaveLength(13));
    });

    it.each([
      ['não há recente', () => Promise.resolve([]), undefined],
      ['a pasta do último sumiu', () => Promise.resolve([{ ...recent, available: false }]), undefined],
      ['o host não lista os recentes', () => Promise.reject(new Error('host')), undefined],
      [
        'a reabertura falha',
        () => Promise.resolve([{ ...recent, available: true }]),
        () => Promise.reject(new Error('sumiu'))
      ]
    ])('quando %s, o aviso aparece assim que a restauração termina', async (_case, recents, openRecent) => {
      renderRestoring({ pick: vi.fn(), recents, openRecent: openRecent ?? vi.fn() });

      expect(await within(areaPanel('Projetos')).findByRole('button', { name: 'Abrir um projeto' })).toBeVisible();
      expect(
        within(areaPanel('Projetos')).getByText('Abra um projeto para liberar as telas que dependem dele.')
      ).toBeInTheDocument();
    });
  });

  it('o botão Atividade do topo diz o que abre, sem mudar o nome', () => {
    renderShell();

    const toggle = screen.getByRole('button', { name: 'Atividade' });
    expect(toggle).toHaveAttribute('title', 'O que espera você e o que está rodando');
  });

  it('sem projeto, o painel mostra só o que funciona e guarda o resto em "Depois de abrir um projeto"', async () => {
    renderShell('/infraestrutura');
    const panel = areaPanel('Projetos');

    expect(shownLabels(panel)).toEqual([
      'Ciclo de engenharia',
      'Execuções',
      'Infraestrutura',
      'Portfólio',
      'Assistente'
    ]);
    const later = within(panel).getByText('Depois de abrir um projeto');
    await userEvent.click(later);
    expect(shownLabels(panel)).toEqual([
      'Ciclo de engenharia',
      'Execuções',
      'Infraestrutura',
      'Portfólio',
      'Assistente',
      'Resumo do projeto',
      'Arquitetura',
      'Conhecimento',
      'Banco de dados',
      'Regras e assistentes',
      'Histórico do projeto',
      'Andamento',
      'Relatório'
    ]);
  });

  it('sem projeto, a seção guardada abre sozinha quando a tela atual é uma delas', () => {
    renderShell('/seguranca');

    expect(within(areaPanel('Qualidade')).getByRole('link', { name: 'Segurança' })).toHaveAttribute(
      'aria-current',
      'page'
    );
  });

  it('com projeto, todas as telas ficam à vista e a seção guardada some', async () => {
    renderShell('/projeto');
    await userEvent.click(screen.getByRole('button', { name: 'escolher' }));

    const panel = areaPanel('Projetos');
    await waitFor(() => expect(within(panel).getAllByRole('link')).toHaveLength(13));
    expect(within(panel).queryByText('Depois de abrir um projeto')).not.toBeInTheDocument();
  });

  it('a área em que o perfil não tem tela esperando um projeto não traz o aviso', () => {
    // Quem é de Qualidade não vê, nestas áreas, nenhuma tela que dependa de projeto: não há o que liberar.
    saveUsageProfiles(['quality']);
    for (const [route, name] of [
      ['/execucoes', 'Projetos'],
      ['/conexoes', 'Conexões'],
      ['/rotinas', 'Inteligência']
    ] as const) {
      const { unmount } = renderShell(route);
      expect(within(areaPanel(name)).queryByRole('button', { name: 'Abrir um projeto' })).not.toBeInTheDocument();
      expect(within(areaPanel(name)).queryByText('Depois de abrir um projeto')).not.toBeInTheDocument();
      unmount();
    }
  });

  it('para quem é de Gestão, Projetos avisa o que depende de um projeto, e guarda só Andamento e Relatório', async () => {
    saveUsageProfiles(['management']);
    renderShell('/portfolio');
    const panel = areaPanel('Projetos');

    expect(within(panel).getByText('Abra um projeto para liberar as telas que dependem dele.')).toBeInTheDocument();
    expect(within(panel).getByRole('button', { name: 'Abrir um projeto' })).toBeInTheDocument();
    expect(shownLabels(panel)).toEqual(['Portfólio', 'Assistente']);

    await userEvent.click(screen.getByRole('button', { name: 'escolher' }));
    await waitFor(() =>
      expect(within(panel).queryByRole('button', { name: 'Abrir um projeto' })).not.toBeInTheDocument()
    );
    expect(shownLabels(panel)).toEqual(['Portfólio', 'Andamento', 'Assistente', 'Relatório']);
    expect(within(panel).queryByText('Depois de abrir um projeto')).not.toBeInTheDocument();
  });

  it('numa tela interna a área segue marcada, como conjunto, e a tela em que a área abre não', () => {
    renderShell('/projeto/harness');

    expect(within(areas()).getByRole('link', { name: 'Projetos' })).toHaveAttribute('aria-current', 'true');
    expect(within(areas()).getByRole('link', { name: 'Inteligência' })).not.toHaveAttribute('aria-current');
    const panel = areaPanel('Projetos');
    expect(within(panel).getByRole('link', { name: 'Regras e assistentes' })).toHaveAttribute('aria-current', 'page');
    expect(within(panel).getByRole('link', { name: 'Resumo do projeto' })).not.toHaveAttribute('aria-current');
  });

  it('Projetos, Qualidade, Inteligência, Conexões e Configurações têm cada uma o seu painel', () => {
    const projectsReady = ['Ciclo de engenharia', 'Execuções', 'Infraestrutura', 'Portfólio', 'Assistente'];
    const projectsWaiting = [
      'Resumo do projeto',
      'Arquitetura',
      'Conhecimento',
      'Banco de dados',
      'Regras e assistentes',
      'Histórico do projeto',
      'Andamento',
      'Relatório'
    ];
    const cases: [string, string, string[]][] = [
      // "Depois de abrir um projeto" abre porque a tela atual precisa de pasta.
      ['/linha-do-tempo', 'Projetos', [...projectsReady, ...projectsWaiting]],
      // Só a decisão humana não precisa de pasta: sem projeto, a seção guardada abre porque a tela atual é uma das outras.
      ['/qualidade', 'Qualidade', ['Para revisar', 'Revisão de código', 'Avaliações do sistema', 'Segurança']],
      [
        '/qualidade/avaliacoes',
        'Qualidade',
        ['Para revisar', 'Revisão de código', 'Avaliações do sistema', 'Segurança']
      ],
      // O pedido não está na lista, mas a tela dele é de Projetos: a área segue marcada e o painel, à vista.
      ['/pedido', 'Projetos', projectsReady],
      ['/execucoes', 'Projetos', projectsReady],
      ['/para-revisar', 'Qualidade', ['Para revisar']],
      // Sem projeto: o que não depende dele fica à vista, direto, sem seção de custo à parte.
      ['/portfolio', 'Projetos', projectsReady],
      // "Depois de abrir um projeto" abre porque a tela atual precisa de pasta.
      ['/gestao/relatorio', 'Projetos', [...projectsReady, ...projectsWaiting]],
      ['/rotinas', 'Inteligência', ['Modelos de IA', 'Agentes de IA', 'Rotinas', 'Uso de modelos']],
      ['/cloud', 'Conexões', ['Visão geral', 'Serviços', 'Nuvem']],
      [
        '/configuracoes/diagnostico',
        'Configurações',
        ['Geral', 'Idioma', 'Notificações', 'Atualizações', 'Diagnóstico', 'Sobre', 'Voltar ao Spock']
      ]
    ];
    for (const [route, name, items] of cases) {
      const { unmount } = renderShell(route);
      expect(shownLabels(areaPanel(name))).toEqual(items);
      expect(within(areas()).getByRole('link', { name })).toHaveAttribute('aria-current');
      unmount();
    }

    // O Assistente está à vista, sem o disclosure que o guardava.
    const { unmount } = renderShell('/portfolio');
    expect(within(areaPanel('Projetos')).queryByText('Perguntar e acompanhar custo')).not.toBeInTheDocument();
    unmount();
  });

  it('um item com abas fica marcado em qualquer uma delas, e a página mostra as abas', () => {
    renderShell('/projeto/catalogo', <Page title="Catálogo" />);

    expect(within(areaPanel('Projetos')).getByRole('link', { name: 'Regras e assistentes' })).toHaveAttribute(
      'aria-current',
      'page'
    );
    const tabs = screen.getByRole('navigation', { name: 'Seções de Regras e assistentes' });
    expect(within(tabs).getByRole('link', { name: 'Biblioteca de capacidades' })).toHaveAttribute(
      'aria-current',
      'page'
    );
    expect(within(tabs).getByRole('link', { name: 'Estado e revisões' })).toHaveAttribute('href', '/projeto/harness');
  });

  it('Configurar é uma aba de Regras e assistentes, e o item fica marcado nela', () => {
    renderShell('/configurar', <Page title="Configurar" />);

    const tabs = screen.getByRole('navigation', { name: 'Seções de Regras e assistentes' });
    expect(within(tabs).getByRole('link', { name: 'Configurar' })).toHaveAttribute('aria-current', 'page');
    expect(within(areaPanel('Projetos')).getByRole('link', { name: 'Regras e assistentes' })).toHaveAttribute(
      'aria-current',
      'page'
    );
    expect(within(areas()).getByRole('link', { name: 'Projetos' })).toHaveAttribute('aria-current', 'true');
  });

  it('Banco de dados é uma tela de Projetos: a área e o item ficam marcados, e Conexões não', () => {
    renderShell('/projeto/banco');

    expect(within(areas()).getByRole('link', { name: 'Projetos' })).toHaveAttribute('aria-current', 'true');
    expect(within(areas()).getByRole('link', { name: 'Conexões' })).not.toHaveAttribute('aria-current');
    expect(within(areaPanel('Projetos')).getByRole('link', { name: 'Banco de dados' })).toHaveAttribute(
      'aria-current',
      'page'
    );
  });

  it('Agentes de IA é um item de Inteligência e divide Pedir / Usar na IDE', () => {
    renderShell('/agentes', <Page title="Pedir" />);

    expect(within(areas()).getByRole('link', { name: 'Inteligência' })).toHaveAttribute('aria-current', 'true');
    expect(within(areaPanel('Inteligência')).getByRole('link', { name: 'Agentes de IA' })).toHaveAttribute(
      'aria-current',
      'page'
    );
    const sections = screen.getByRole('navigation', { name: 'Seções de Agentes de IA' });
    expect(within(sections).getByRole('link', { name: 'Pedir' })).toHaveAttribute('aria-current', 'page');
    expect(within(sections).getByRole('link', { name: 'Usar na IDE' })).toHaveAttribute('href', '/agentes/ide');
  });

  it('a Visão geral das conexões só fica marcada na própria tela, não nas telas abaixo do mesmo prefixo', () => {
    const { unmount } = renderShell('/conexoes', <Page title="Visão geral" />);
    expect(within(areaPanel('Conexões')).getByRole('link', { name: /Visão geral/ })).toHaveAttribute(
      'aria-current',
      'page'
    );
    expect(within(areas()).getByRole('link', { name: 'Conexões' })).toHaveAttribute('aria-current', 'page');
    unmount();

    // Os Modelos de IA estão sob o mesmo prefixo, mas são da Inteligência: nem a Visão geral nem a área Conexões se marcam.
    renderShell('/conexoes/modelos', <Page title="Modelos de IA" />);
    expect(queryAreaPanel('Conexões')).not.toBeInTheDocument();
    expect(within(areas()).getByRole('link', { name: 'Conexões' })).not.toHaveAttribute('aria-current');
    expect(within(areaPanel('Inteligência')).getByRole('link', { name: /Modelos de IA/ })).toHaveAttribute(
      'aria-current',
      'page'
    );
  });

  it('a tela que não divide item com outra não mostra abas', () => {
    renderShell('/projeto/conhecimento', <Page title="Conhecimento" />);

    expect(screen.queryByRole('navigation', { name: /^Seções de/ })).not.toBeInTheDocument();
  });

  it('nenhum item à vista repete o ícone de outro', () => {
    renderShell('/projeto');

    const icons = within(areas())
      .getAllByRole('link')
      .map((link) => link.querySelector('svg')?.innerHTML);
    expect(icons.every(Boolean)).toBe(true);
    expect(new Set(icons).size).toBe(icons.length);
  });

  it('para quem é de Gestão, a área Projetos abre no Portfólio, com ou sem projeto', async () => {
    saveUsageProfiles(['management']);
    renderShell();
    expect(within(areas()).getByRole('link', { name: 'Projetos' })).toHaveAttribute('href', '/portfolio');

    await userEvent.click(screen.getByRole('button', { name: 'escolher' }));
    await within(screen.getByRole('banner')).findByRole('button', { name: 'Projeto: EmpregaNetAPI' });

    expect(within(areas()).getByRole('link', { name: 'Projetos' })).toHaveAttribute('href', '/portfolio');
  });

  it('trocar de área leva à tela dela, troca o painel e não troca o projeto', async () => {
    renderShell('/projeto');
    await userEvent.click(screen.getByRole('button', { name: 'escolher' }));
    const header = screen.getByRole('banner');
    await within(header).findByRole('button', { name: 'Projeto: EmpregaNetAPI' });

    await userEvent.click(within(areas()).getByRole('link', { name: 'Conexões' }));

    expect(screen.getByTestId('where')).toHaveTextContent('/conexoes');
    expect(areaPanel('Conexões')).toBeInTheDocument();
    expect(queryAreaPanel('Projetos')).not.toBeInTheDocument();
    expect(within(header).getByRole('button', { name: 'Projeto: EmpregaNetAPI' })).toBeInTheDocument();
  });

  it('trocar de tela volta o conteúdo ao topo e leva o foco para ele; ao abrir, não mexe no foco', async () => {
    renderShell('/projeto');
    const main = screen.getByRole('main');
    main.scrollTo = vi.fn();
    expect(main).not.toHaveFocus();

    await userEvent.click(within(areaPanel('Projetos')).getByRole('link', { name: 'Ciclo de engenharia' }));

    expect(screen.getByTestId('where')).toHaveTextContent('/ciclo');
    expect(main.scrollTo).toHaveBeenCalledWith({ top: 0 });
    expect(main).toHaveFocus();
  });

  it('o atalho "Ir para o conteúdo" move o foco para a área principal, sem mudar a rota', async () => {
    renderShell();

    await userEvent.click(screen.getByRole('button', { name: 'Ir para o conteúdo' }));

    expect(screen.getByRole('main')).toHaveFocus();
  });

  it('a navegação por teclado segue a ordem do documento: atalho, marca, barra de título, áreas', async () => {
    renderShell();
    const titleBar = within(screen.getByRole('banner'));

    await userEvent.tab();
    expect(screen.getByRole('button', { name: 'Ir para o conteúdo' })).toHaveFocus();
    await userEvent.tab();
    expect(screen.getByRole('link', { name: /Spock Studio/ })).toHaveFocus();
    await userEvent.tab();
    expect(titleBar.getAllByRole('button')[0]).toHaveFocus();
    await userEvent.tab();
    await userEvent.tab();
    await userEvent.tab();
    await userEvent.tab();
    expect(screen.getByRole('link', { name: 'Home' })).toHaveFocus();
  });

  it('a barra de título mostra os controles da janela só dentro do aplicativo desktop', async () => {
    const browser = renderShell();
    expect(screen.queryByRole('group', { name: 'Controles da janela' })).not.toBeInTheDocument();
    browser.unmount();

    (window as unknown as Record<string, unknown>).__TAURI_INTERNALS__ = {};
    invoke.mockResolvedValue('ready');
    renderShell();

    expect(await screen.findByRole('group', { name: 'Controles da janela' })).toBeInTheDocument();
  });

  it('não tem violações estruturais de acessibilidade, no início e dentro de uma área', async () => {
    const home = renderShell();
    await expectNoA11yViolations(home.container);
    home.unmount();

    const { container } = renderShell('/projeto');
    await expectNoA11yViolations(container);
  });
});

describe('AppShell · trabalho do motor', () => {
  it('uma espera longa acende a linha no alto da área de trabalho, e ela apaga quando acaba', async () => {
    vi.useFakeTimers();
    try {
      renderShell();
      expect(screen.queryByTestId('engine-working')).not.toBeInTheDocument();

      let end!: () => void;
      act(() => {
        end = beginEngineRequest();
      });
      act(() => vi.advanceTimersByTime(600));
      expect(screen.getByTestId('engine-working')).toBeInTheDocument();

      act(() => end());
      act(() => vi.advanceTimersByTime(500));
      expect(screen.queryByTestId('engine-working')).not.toBeInTheDocument();
    } finally {
      vi.useRealTimers();
    }
  });
});

describe('AppShell · ajuda', () => {
  it('o botão do topo abre o mapa das áreas em linguagem simples, que se fecha com Esc', async () => {
    renderShell();

    await userEvent.click(screen.getByRole('button', { name: 'Ajuda' }));

    const help = screen.getByRole('dialog', { name: 'Ajuda' });
    expect(
      within(help).getByText(
        'O código, as regras da IA e o banco de dados do projeto aberto, o ciclo até a entrega e os prazos e riscos de todos os projetos.'
      )
    ).toBeInTheDocument();
    expect(
      within(help)
        .getAllByRole('term')
        .map((term) => term.textContent)
    ).toEqual(['Home', 'Inteligência', 'Projetos', 'Qualidade', 'Conexões', 'Configurações']);

    await userEvent.keyboard('{Escape}');
    await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Ajuda' })).not.toBeInTheDocument());
  });

  it('"Abrir a configuração guiada" leva à configuração guiada e fecha a ajuda', async () => {
    renderShell('/execucoes');

    await userEvent.click(screen.getByRole('button', { name: 'Ajuda' }));
    await userEvent.click(screen.getByRole('button', { name: 'Abrir a configuração guiada' }));

    expect(screen.getByTestId('where')).toHaveTextContent('/boas-vindas');
    await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Ajuda' })).not.toBeInTheDocument());
  });

  it('"Ver os atalhos de teclado" troca a ajuda pela lista de atalhos', async () => {
    renderShell();

    await userEvent.click(screen.getByRole('button', { name: 'Ajuda' }));
    await userEvent.click(screen.getByRole('button', { name: 'Ver os atalhos de teclado' }));

    expect(await screen.findByRole('dialog', { name: 'Atalhos de teclado' })).toBeInTheDocument();
  });
});

describe('AppShell · busca', () => {
  it('o botão do topo abre a paleta, que se fecha com Esc', async () => {
    renderShell();

    await userEvent.click(
      within(screen.getByRole('banner')).getByRole('button', { name: /Ir para tela, pedido ou comando/ })
    );
    expect(screen.getByRole('combobox', { name: 'Tela, projeto, comando ou pedido' })).toBeInTheDocument();

    await userEvent.keyboard('{Escape}');
    await waitFor(() => expect(screen.queryByRole('combobox')).not.toBeInTheDocument());
  });

  it('Ctrl+K abre e fecha a paleta de qualquer tela', async () => {
    renderShell('/gestao');

    await userEvent.keyboard('{Control>}k{/Control}');
    expect(screen.getByRole('combobox')).toBeInTheDocument();

    await userEvent.keyboard('{Control>}k{/Control}');
    await waitFor(() => expect(screen.queryByRole('combobox')).not.toBeInTheDocument());
  });

  it('escolher uma tela leva a ela', async () => {
    renderShell();

    await userEvent.keyboard('{Control>}k{/Control}');
    await userEvent.type(screen.getByRole('combobox'), 'relatorio{Enter}');

    expect(screen.getByTestId('where')).toHaveTextContent('/gestao/relatorio');
  });

  it('um comando da paleta age sobre o próprio shell, como mostrar os atalhos', async () => {
    renderShell();

    await userEvent.keyboard('{Control>}k{/Control}');
    await userEvent.type(screen.getByRole('combobox'), 'atalhos de teclado{Enter}');

    expect(await screen.findByRole('dialog', { name: 'Atalhos de teclado' })).toBeInTheDocument();
  });
});

describe('AppShell · trilha', () => {
  it('a página mostra onde está: a área, que leva à tela dela, e o nome da tela', () => {
    renderShell('/projeto/conhecimento', <Page title="Conhecimento" />);

    const trail = within(screen.getByRole('main')).getByRole('navigation', { name: 'Trilha de navegação' });
    expect(within(trail).getByRole('link', { name: 'Projetos' })).toHaveAttribute('href', '/projeto');
    expect(within(trail).getByText('Conhecimento')).toBeInTheDocument();
  });

  it('o pedido de engenharia, fora da lista do menu, segue com a trilha e com a área marcada', () => {
    renderShell('/pedido', <Page title="Pedido de engenharia" />);

    const trail = within(screen.getByRole('main')).getByRole('navigation', { name: 'Trilha de navegação' });
    expect(within(trail).getByRole('link', { name: 'Projetos' })).toHaveAttribute('href', '/projeto');
    expect(within(trail).getByText('Pedidos')).toBeInTheDocument();
    expect(within(areas()).getByRole('link', { name: 'Projetos' })).toHaveAttribute('aria-current', 'true');
    expect(within(areaPanel('Projetos')).queryByRole('link', { name: 'Pedidos' })).not.toBeInTheDocument();
  });

  it('o elo da área leva à tela em que ela abre para o perfil de quem usa', () => {
    saveUsageProfiles(['management']);
    renderShell('/gestao/relatorio', <Page title="Relatório" />);

    const trail = within(screen.getByRole('main')).getByRole('navigation', { name: 'Trilha de navegação' });
    expect(within(trail).getByRole('link', { name: 'Projetos' })).toHaveAttribute('href', '/portfolio');
  });

  it('o início não tem trilha', () => {
    renderShell('/', <Page title="Início" />);

    expect(screen.queryByRole('navigation', { name: 'Trilha de navegação' })).not.toBeInTheDocument();
  });
});

describe('AppShell · topo', () => {
  it('mostra o projeto aberto e muda quando a pessoa escolhe outra pasta', async () => {
    renderShell();
    const header = screen.getByRole('banner');

    expect(within(header).getByRole('button', { name: /Nenhum projeto aberto/ })).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'escolher' }));

    expect(await within(header).findByRole('button', { name: 'Projeto: EmpregaNetAPI' })).toBeInTheDocument();
  });

  it('o estado do motor aparece uma vez só, na barra de status, junto da versão do pacote', () => {
    renderShell('/projeto');

    const statusbar = screen.getByRole('contentinfo');
    expect(within(statusbar).getByRole('status')).toHaveTextContent('Prévia no navegador');
    expect(within(statusbar).getByText(/^v\d+\.\d+\.\d+/)).toBeInTheDocument();
    expect(screen.getAllByRole('status')).toHaveLength(1);
    const header = screen.getByRole('banner');
    expect(within(header).queryByText(/^v\d+\.\d+\.\d+/)).not.toBeInTheDocument();
    // As Configurações são uma área da barra, não um link perdido na barra de status.
    expect(within(statusbar).queryByRole('link', { name: 'Configurações' })).not.toBeInTheDocument();
  });
});

describe('AppShell · estado do motor', () => {
  it('fora do aplicativo desktop não finge que há motor', () => {
    renderShell();

    const status = screen.getByRole('status');
    expect(status).toHaveTextContent('Prévia no navegador');
    expect(status).toHaveTextContent('Sem motor local');
  });

  it('no aplicativo, mostra o estado que o host informa', async () => {
    (window as unknown as Record<string, unknown>).__TAURI_INTERNALS__ = {};
    invoke.mockResolvedValue('ready');
    renderShell();

    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Pronto para usar'));
    expect(invoke).toHaveBeenCalledWith('engine_status');
  });

  it('acompanha os eventos do motor, incluindo a falha', async () => {
    (window as unknown as Record<string, unknown>).__TAURI_INTERNALS__ = {};
    invoke.mockResolvedValue('starting');
    renderShell();
    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Iniciando o motor'));

    const handler = listen.mock.calls[0]![1] as (event: { payload: unknown }) => void;
    act(() => handler({ payload: 'crashed' }));

    expect(screen.getByRole('status')).toHaveTextContent(
      'Motor indisponível. Reinicie-o em Configurações › Diagnóstico.'
    );
  });

  it('inteligência indisponível não aparece como motor caído', async () => {
    (window as unknown as Record<string, unknown>).__TAURI_INTERNALS__ = {};
    invoke.mockResolvedValue({ engine: 'ready', aiRuntime: 'unavailable' });
    renderShell();

    const status = await screen.findByRole('status');
    expect(status).toHaveTextContent('Motor pronto. A inteligência local não está disponível.');
    expect(status).not.toHaveTextContent('Motor indisponível');
  });

  it('um valor desconhecido do host nunca vira "pronto"', async () => {
    (window as unknown as Record<string, unknown>).__TAURI_INTERNALS__ = {};
    invoke.mockResolvedValue('qualquer-coisa');
    renderShell();

    await waitFor(() => expect(invoke).toHaveBeenCalled());
    expect(screen.getByRole('status')).toHaveTextContent('Verificando o motor');
    expect(screen.getByRole('status')).not.toHaveTextContent('Pronto para usar');
  });
});

describe('AppShell · atividade', () => {
  const run = (runId: string, state: string) => ({
    runId,
    projectId: 'p-1',
    projectName: 'loja-api',
    kind: 'workflow',
    state,
    startedAt: '2026-11-20T10:00:00Z',
    finishedAt: null,
    live: state === 'running',
    interrupted: false,
    changesApplied: false,
    reverted: false,
    canRevert: false,
    revertsRunId: null,
    error: null,
    operations: 0,
    pending: 0,
    notApplied: 0,
    tokens: null
  });

  const host = (summary: { running: number; awaitingApproval: number } | 'falha') => {
    (window as unknown as Record<string, unknown>).__TAURI_INTERNALS__ = {};
    type Envelope = { method?: string; params?: { states?: string[] } };
    invoke.mockImplementation(async (command: string, args?: { envelope?: Envelope }) => {
      if (command === 'engine_status') return 'ready';
      if (summary === 'falha') throw { code: 'ENGINE_STOPPED', message: 'motor parado' };
      if (args?.envelope?.method === 'timeline.read') return timelineFixture;
      const open = args?.envelope?.params?.states !== undefined;
      return {
        runs: open ? [run('r-1', 'awaiting_approval')] : [run('r-1', 'awaiting_approval'), run('r-2', 'completed')],
        nextCursor: null,
        summary: { total: 3, completed: 0, failed: 0, ...summary }
      };
    });
  };

  const toggle = () => within(screen.getByRole('banner')).getByRole('button', { name: /^Atividade/ });
  const panel = () => screen.getByRole('complementary', { name: 'Atividade' });

  it('a área Projetos avisa o que espera aprovação e o que está andando, e o nome do link diz os dois', async () => {
    host({ running: 2, awaitingApproval: 1 });
    renderShell();

    const link = await within(areas()).findByRole('link', {
      name: /Projetos.*1 aguardando aprovação, 2 em andamento/
    });
    expect(link).toHaveAttribute('href', '/projeto');
    expect(toggle()).toHaveAccessibleName(/1 aguardando aprovação, 2 em andamento/);
    // A fila de revisão avisa na Qualidade, onde está o Para revisar; as outras áreas seguem só com o nome.
    expect(within(areas()).getByRole('link', { name: /Qualidade.*1 execução espera você/ })).toHaveAttribute(
      'href',
      '/qualidade/avaliacoes'
    );
    for (const name of ['Inteligência', 'Conexões', 'Configurações']) {
      expect(within(areas()).getByRole('link', { name })).toBeInTheDocument();
    }
  });

  it('só com execuções andando, a Qualidade não avisa: não há nada esperando a decisão', async () => {
    host({ running: 2, awaitingApproval: 0 });
    renderShell();

    await within(areas()).findByRole('link', { name: /Projetos.*2 em andamento/ });
    expect(within(areas()).getByRole('link', { name: 'Qualidade' })).toBeInTheDocument();
  });

  it('a área não avisa o que o perfil não acha dentro dela: quem é de Gestão não vê Execuções em Projetos', async () => {
    saveUsageProfiles(['management']);
    host({ running: 2, awaitingApproval: 1 });
    renderShell();

    await waitFor(() => expect(toggle()).toHaveAccessibleName(/1 aguardando aprovação, 2 em andamento/));
    expect(within(areas()).getByRole('link', { name: 'Projetos' })).toBeInTheDocument();
  });

  it('dentro da área Projetos, o aviso acompanha o item Execuções', async () => {
    host({ running: 3, awaitingApproval: 0 });
    renderShell('/execucoes');

    expect(
      await within(areaPanel('Projetos')).findByRole('link', { name: /Execuções.*3 em andamento/ })
    ).toBeInTheDocument();
  });

  it('o item Para revisar leva o número de execuções que esperam aprovação, e só ele', async () => {
    host({ running: 3, awaitingApproval: 2 });
    const quality = renderShell('/para-revisar');

    const review = await within(areaPanel('Qualidade')).findByRole('link', {
      name: /Para revisar.*2 execuções esperam você/
    });
    expect(review).toHaveAttribute('href', '/para-revisar');
    for (const link of within(areaPanel('Qualidade')).getAllByRole('link')) {
      if (link !== review) expect(link).not.toHaveTextContent(/esperam você/);
    }
    quality.unmount();

    // O contador "esperam você" é só do item Para revisar; Execuções leva o aviso de andamento/aprovação.
    renderShell('/execucoes');
    const runs = await within(areaPanel('Projetos')).findByRole('link', { name: /^Execuções.*2 aguardando aprovação/ });
    expect(runs).not.toHaveTextContent(/esperam você/);
  });

  it('a barra de status avisa o que espera aprovação, com a leitura do indicador de execuções, e leva à Central', async () => {
    host({ running: 0, awaitingApproval: 1 });
    renderShell('/projeto');

    const link = await within(screen.getByRole('contentinfo')).findByRole('link', { name: '1 execução espera você' });

    expect(link).toHaveAttribute('href', '/para-revisar');
    await userEvent.click(link);
    expect(screen.getByTestId('where')).toHaveTextContent('/para-revisar');
  });

  it('a barra de status avisa o que está em andamento e leva a Execuções', async () => {
    host({ running: 2, awaitingApproval: 0 });
    renderShell('/projeto');

    const link = await within(screen.getByRole('contentinfo')).findByRole('link', {
      name: '2 execuções em andamento'
    });

    expect(link).toHaveAttribute('href', '/execucoes');
    await userEvent.click(link);
    expect(screen.getByTestId('where')).toHaveTextContent('/execucoes');
  });

  it('sem nada aprovado a esperar, a barra de status não mostra o aviso de revisão', async () => {
    host({ running: 1, awaitingApproval: 0 });
    renderShell('/projeto');

    await within(screen.getByRole('contentinfo')).findByRole('link', { name: '1 execução em andamento' });
    expect(within(screen.getByRole('contentinfo')).queryByRole('link', { name: /espera|esperam/ })).toBeNull();
  });

  it('sem nada andando o link fica só com o nome', async () => {
    host({ running: 0, awaitingApproval: 0 });
    renderShell();

    await waitFor(() => expect(invoke).toHaveBeenCalledWith('engine_request', expect.anything()));
    expect(within(areas()).getByRole('link', { name: 'Projetos' })).toBeInTheDocument();
    expect(within(areas()).getByRole('link', { name: 'Qualidade' })).toBeInTheDocument();
  });

  it('se a leitura falha o menu segue sem aviso e sem erro na tela', async () => {
    host('falha');
    renderShell();

    await waitFor(() => expect(invoke).toHaveBeenCalledWith('engine_request', expect.anything()));
    expect(within(areas()).getByRole('link', { name: 'Projetos' })).toBeInTheDocument();
    expect(screen.queryByRole('alert')).toBeNull();
  });

  it('fora do aplicativo não há motor para perguntar', () => {
    renderShell();

    expect(invoke).not.toHaveBeenCalled();
    expect(within(areas()).getByRole('link', { name: 'Projetos' })).toBeInTheDocument();
  });

  it('o painel começa fechado; o botão do topo o abre, leva o foco para ele e diz que está aberto', async () => {
    renderShell();
    expect(screen.queryByRole('complementary')).not.toBeInTheDocument();
    expect(toggle()).toHaveAttribute('aria-expanded', 'false');

    await userEvent.click(toggle());

    expect(panel()).toHaveFocus();
    expect(toggle()).toHaveAttribute('aria-expanded', 'true');
    expect(within(panel()).getByText(/Sem motor local, não há atividade nesta prévia/)).toBeInTheDocument();
    expect(within(panel()).getByRole('link', { name: 'Ver todas as execuções' })).toHaveAttribute('href', '/execucoes');
  });

  it('fechar pelo painel devolve o foco ao botão que o abre', async () => {
    renderShell();
    await userEvent.click(toggle());

    await userEvent.click(within(panel()).getByRole('button', { name: 'Fechar o painel de atividade' }));

    expect(screen.queryByRole('complementary')).not.toBeInTheDocument();
    expect(toggle()).toHaveFocus();
  });

  it('Ctrl+. abre e fecha o painel, e a escolha vale para a próxima abertura do aplicativo', async () => {
    const { unmount } = renderShell();

    await userEvent.keyboard('{Control>}.{/Control}');
    expect(panel()).toBeInTheDocument();
    unmount();

    renderShell();
    expect(panel()).toBeInTheDocument();
    // O painel que reabre sozinho não puxa o foco.
    expect(panel()).not.toHaveFocus();

    await userEvent.keyboard('{Control>}.{/Control}');
    expect(screen.queryByRole('complementary')).not.toBeInTheDocument();
  });

  it('com o motor, separa o que espera a pessoa do que já aconteceu, e cada linha abre o detalhe', async () => {
    host({ running: 0, awaitingApproval: 1 });
    renderShell();
    await userEvent.click(toggle());

    const tasks = await within(panel()).findByRole('tab', { name: 'Tarefas (1)' });
    expect(tasks).toHaveAttribute('aria-selected', 'true');
    expect(within(panel()).getByRole('button', { name: /Pedido de engenharia.*Aguardando aprovação/ })).toHaveAttribute(
      'aria-haspopup',
      'dialog'
    );

    await userEvent.click(within(panel()).getByRole('tab', { name: 'Feed' }));

    // O que está nas tarefas não se repete no feed.
    const feed = within(panel()).getByRole('list', { name: 'Execuções recentes' });
    expect(within(feed).getAllByRole('button')).toHaveLength(1);
    expect(within(feed).getByRole('button', { name: /Concluído/ })).toBeInTheDocument();
  });

  it('a divisória ajusta a largura do painel pelo teclado, dentro dos limites', async () => {
    renderShell();
    await userEvent.click(toggle());
    const divider = screen.getByRole('separator', { name: 'Largura do painel de atividade' });
    const before = Number(divider.getAttribute('aria-valuenow'));
    divider.focus();

    await userEvent.keyboard('{ArrowLeft}');
    expect(Number(divider.getAttribute('aria-valuenow'))).toBe(before + 32);

    // A janela do teste tem 1024 px: o painel não passa da metade nem fica menor que o mínimo.
    await userEvent.keyboard('{End}');
    expect(divider).toHaveAttribute('aria-valuenow', '512');
    await userEvent.keyboard('{ArrowLeft}');
    expect(divider).toHaveAttribute('aria-valuenow', '512');
    await userEvent.keyboard('{Home}{ArrowRight}');
    expect(divider).toHaveAttribute('aria-valuenow', '288');
  });

  it('a largura escolhida vale para a próxima abertura do aplicativo', async () => {
    const { unmount } = renderShell();
    await userEvent.click(toggle());
    screen.getByRole('separator', { name: 'Largura do painel de atividade' }).focus();
    await userEvent.keyboard('{ArrowLeft}{ArrowLeft}');
    unmount();

    renderShell();

    expect(screen.getByRole('separator', { name: 'Largura do painel de atividade' })).toHaveAttribute(
      'aria-valuenow',
      '400'
    );
  });

  it('uma largura guardada que não é número é ignorada', () => {
    window.localStorage.setItem('spock.activity', 'open');
    window.localStorage.setItem('spock.activityWidth', 'qualquer-coisa');
    renderShell();

    expect(screen.getByRole('separator', { name: 'Largura do painel de atividade' })).toHaveAttribute(
      'aria-valuenow',
      '336'
    );
  });

  it('a aba Projeto mostra o que aconteceu no projeto aberto, e sem projeto diz o que fazer', async () => {
    host({ running: 0, awaitingApproval: 0 });
    renderShell();
    await userEvent.click(toggle());
    await userEvent.click(await within(panel()).findByRole('tab', { name: 'Projeto' }));

    expect(within(panel()).getByText('Abra um projeto para ver o que aconteceu nele.')).toBeInTheDocument();
    // A linha do tempo só é pedida com um projeto aberto.
    expect(invoke).not.toHaveBeenCalledWith(
      'engine_request',
      expect.objectContaining({ envelope: expect.objectContaining({ method: 'timeline.read' }) })
    );

    await userEvent.click(screen.getByRole('button', { name: 'escolher' }));

    const events = await within(panel()).findByRole('list', { name: 'Acontecimentos de EmpregaNetAPI' });
    expect(within(events).getByText('Decisão: Adiar o marco em duas semanas')).toBeInTheDocument();
    expect(invoke).toHaveBeenCalledWith(
      'engine_request',
      expect.objectContaining({
        envelope: expect.objectContaining({ method: 'timeline.read', params: { projectId: 'p-1', limit: 30 } })
      })
    );
  });

  it('a aba do projeto só lê a linha do tempo quando a pessoa a abre', async () => {
    host({ running: 0, awaitingApproval: 0 });
    renderShell();
    await userEvent.click(screen.getByRole('button', { name: 'escolher' }));
    await userEvent.click(toggle());
    await within(panel()).findByRole('tab', { name: /^Tarefas/ });

    expect(invoke).not.toHaveBeenCalledWith(
      'engine_request',
      expect.objectContaining({ envelope: expect.objectContaining({ method: 'timeline.read' }) })
    );
  });

  it('não tem violações estruturais de acessibilidade com o painel aberto', async () => {
    const { container } = renderShell('/projeto');
    await userEvent.click(toggle());

    await expectNoA11yViolations(container);
  });
});

describe('AppShell · conexões na barra de status', () => {
  const statusbar = () => screen.getByRole('contentinfo');
  const attention = { name: '2 conexões precisam de atenção' };

  /** O motor responde às leituras da Visão geral; `refuse` o faz recusar tudo, como um motor que parou. */
  const host = (refuse = false) => {
    (window as unknown as Record<string, unknown>).__TAURI_INTERNALS__ = {};
    type Envelope = { method?: string; params?: Record<string, unknown> };
    invoke.mockImplementation(async (command: string, args?: { envelope?: Envelope }) => {
      if (command === 'engine_status') return 'ready';
      const method = args?.envelope?.method ?? '';
      const handler = hubHandlers[method];
      if (refuse || !handler) throw { code: 'ENGINE_STOPPED', message: 'motor parado' };
      return handler(args?.envelope?.params ?? {});
    });
  };

  it('com o motor pronto e conexões a olhar, a barra avisa e leva à Visão geral', async () => {
    host();
    renderShell('/projeto');

    const link = await within(statusbar()).findByRole('link', attention);

    expect(link).toHaveAttribute('href', '/conexoes');
    await userEvent.click(link);
    expect(screen.getByTestId('where')).toHaveTextContent('/conexoes');
  });

  it('a área Conexões leva o mesmo aviso, e a Visão geral também; a Inteligência segue só com o nome', async () => {
    host();
    renderShell('/conexoes');

    const area = await within(areas()).findByRole('link', { name: /Conexões.*2 conexões precisam de atenção/ });
    expect(area).toHaveAttribute('href', '/conexoes');
    expect(
      within(areaPanel('Conexões')).getByRole('link', { name: /Visão geral.*2 conexões precisam de atenção/ })
    ).toBeInTheDocument();
    expect(within(areas()).getByRole('link', { name: 'Inteligência' })).toBeInTheDocument();
  });

  it('se a leitura falha, a barra segue sem o aviso e sem erro na tela', async () => {
    host(true);
    renderShell('/projeto');

    await waitFor(() => expect(invoke).toHaveBeenCalledWith('engine_request', expect.anything()));
    expect(within(statusbar()).queryByRole('link', { name: /conexões? precisa/ })).not.toBeInTheDocument();
    expect(screen.queryByRole('alert')).toBeNull();
    expect(within(statusbar()).getByRole('status')).toHaveTextContent('Pronto para usar');
  });

  it('fora do aplicativo não aparece e não pergunta nada ao motor', () => {
    renderShell('/projeto');

    expect(within(statusbar()).queryByRole('link', { name: /conexões? precisa/ })).not.toBeInTheDocument();
    expect(invoke).not.toHaveBeenCalled();
  });

  it('enquanto o motor não está pronto não pergunta', async () => {
    (window as unknown as Record<string, unknown>).__TAURI_INTERNALS__ = {};
    invoke.mockResolvedValue('starting');
    renderShell('/projeto');

    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Iniciando o motor'));
    expect(invoke).not.toHaveBeenCalledWith('engine_request', expect.anything());
  });

  it('não tem violações estruturais de acessibilidade com o aviso à vista', async () => {
    host();
    const { container } = renderShell('/projeto');
    await within(statusbar()).findByRole('link', attention);

    await expectNoA11yViolations(container);
  });
});

describe('AppShell · menu recolhível', () => {
  it('no primeiro uso o painel da área começa recolhido; a barra de áreas continua no lugar', () => {
    window.localStorage.removeItem('spock.rail');
    renderShell('/projeto');

    expect(queryAreaPanel('Projetos')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Mostrar menu' })).toHaveAttribute('aria-expanded', 'false');
    expect(within(areas()).getByRole('link', { name: 'Projetos' })).toHaveAttribute('href', '/projeto');
  });

  it('recolhe e expande o painel da área; a barra de áreas continua no lugar', async () => {
    renderShell('/projeto');
    const button = screen.getByRole('button', { name: 'Esconder menu' });
    expect(button).toHaveAttribute('aria-expanded', 'true');

    await userEvent.click(button);

    expect(queryAreaPanel('Projetos')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Mostrar menu' })).toHaveAttribute('aria-expanded', 'false');
    expect(within(areas()).getByRole('link', { name: 'Projetos' })).toHaveAttribute('href', '/projeto');

    await userEvent.click(screen.getByRole('button', { name: 'Mostrar menu' }));
    expect(areaPanel('Projetos')).toBeInTheDocument();
  });

  it('Ctrl+B faz o mesmo pelo teclado', async () => {
    renderShell('/projeto');

    await userEvent.keyboard('{Control>}b{/Control}');

    expect(queryAreaPanel('Projetos')).not.toBeInTheDocument();
  });

  it('lembra a escolha na próxima vez que o aplicativo abre', async () => {
    const { unmount } = renderShell('/projeto');
    await userEvent.click(screen.getByRole('button', { name: 'Esconder menu' }));
    unmount();

    renderShell('/projeto');

    expect(screen.getByRole('button', { name: 'Mostrar menu' })).toBeInTheDocument();
    expect(queryAreaPanel('Projetos')).not.toBeInTheDocument();
  });

  it('na janela estreita o painel começa recolhido, abre por cima do conteúdo e fecha com Esc ou ao trocar de tela', async () => {
    narrowWindow(NARROW);
    renderShell('/projeto');
    expect(queryAreaPanel('Projetos')).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Mostrar menu' }));
    const panel = areaPanel('Projetos');
    within(panel).getByRole('link', { name: 'Ciclo de engenharia' }).focus();
    await userEvent.keyboard('{Escape}');
    expect(queryAreaPanel('Projetos')).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Mostrar menu' }));
    await userEvent.click(within(areaPanel('Projetos')).getByRole('link', { name: 'Ciclo de engenharia' }));

    expect(screen.getByTestId('where')).toHaveTextContent('/ciclo');
    expect(queryAreaPanel('Projetos')).not.toBeInTheDocument();
  });

  it('o nome da área aparece como dica ao passar o mouse, e é o mesmo do nome acessível', async () => {
    renderShell();
    const connections = within(areas()).getByRole('link', { name: 'Conexões' });

    await userEvent.hover(connections);

    expect(await screen.findByRole('tooltip')).toHaveTextContent(/^Conexões$/);
    expect(connections).toHaveAccessibleName('Conexões');
  });

  it('o resumo do item aparece como dica no painel, sem entrar no nome do link', async () => {
    renderShell('/ciclo');
    const cycle = within(areaPanel('Projetos')).getByRole('link', { name: 'Ciclo de engenharia' });

    await userEvent.hover(cycle);

    expect(await screen.findByRole('tooltip')).toHaveTextContent('Cada tarefa, da demanda à entrega');
    expect(cycle).toHaveAccessibleName('Ciclo de engenharia');
  });
});

describe('AppShell · painel inferior', () => {
  const panel = () => screen.getByRole('region', { name: 'Painel inferior' });
  const statusbar = () => screen.getByRole('contentinfo');

  it('Ctrl+J abre o painel; o Registro fora do aplicativo diz que não há motor', async () => {
    renderShell();
    expect(screen.queryByRole('region', { name: 'Painel inferior' })).not.toBeInTheDocument();

    await userEvent.keyboard('{Control>}j{/Control}');
    await userEvent.click(within(panel()).getByRole('tab', { name: 'Registro' }));

    expect(within(panel()).getByRole('tab', { name: 'Registro' })).toHaveAttribute('aria-selected', 'true');
    expect(within(panel()).getByText('Sem motor local, não há registro nesta prévia.')).toBeInTheDocument();
  });

  it('o atalho do terminal abre na aba Terminal, que explica onde ele roda', async () => {
    renderShell();

    await userEvent.keyboard('{Control>}`{/Control}');

    expect(within(panel()).getByRole('tab', { name: 'Terminal' })).toHaveAttribute('aria-selected', 'true');
    expect(within(panel()).getByText('O terminal roda só no aplicativo desktop.')).toBeInTheDocument();
    expect(within(statusbar()).getByRole('button', { name: 'Terminal' })).toHaveAttribute('aria-expanded', 'true');
  });

  it('o botão da barra de status alterna a aba e fecha quando ela já está à vista', async () => {
    renderShell();
    const output = within(statusbar()).getByRole('button', { name: 'Registro' });

    await userEvent.click(output);
    expect(panel()).toBeVisible();
    await userEvent.click(output);

    expect(screen.queryByRole('region', { name: 'Painel inferior' })).not.toBeInTheDocument();
    expect(output).toHaveAttribute('aria-expanded', 'false');
  });

  it('setas trocam de aba e a divisória ajusta a altura pelo teclado', async () => {
    renderShell();
    await userEvent.keyboard('{Control>}`{/Control}');
    within(panel()).getByRole('tab', { name: 'Terminal' }).focus();

    await userEvent.keyboard('{ArrowRight}');
    expect(within(panel()).getByRole('tab', { name: 'Registro' })).toHaveFocus();

    const divider = within(panel()).getByRole('separator', { name: 'Altura do painel inferior' });
    const before = Number(divider.getAttribute('aria-valuenow'));
    divider.focus();
    await userEvent.keyboard('{ArrowUp}');
    expect(Number(divider.getAttribute('aria-valuenow'))).toBeGreaterThan(before);
  });

  it('fechar com o foco dentro do painel devolve o foco ao conteúdo', async () => {
    renderShell();
    await userEvent.keyboard('{Control>}j{/Control}');
    within(panel()).getByRole('tab', { name: 'Terminal' }).focus();

    await userEvent.keyboard('{Control>}j{/Control}');

    expect(screen.getByRole('main')).toHaveFocus();
  });

  it('o atalho chega mesmo quando quem tem o foco interrompe a propagação, como o terminal faz', async () => {
    renderShell();
    await userEvent.keyboard('{Control>}j{/Control}');
    const tab = within(panel()).getByRole('tab', { name: 'Terminal' });
    tab.addEventListener('keydown', (event) => event.stopPropagation());
    tab.focus();

    await userEvent.keyboard('{Control>}j{/Control}');

    expect(screen.queryByRole('region', { name: 'Painel inferior' })).not.toBeInTheDocument();
    expect(screen.getByRole('main')).toHaveFocus();
  });

  it('lembra que estava aberto na próxima vez que o aplicativo abre', async () => {
    const { unmount } = renderShell();
    await userEvent.keyboard('{Control>}j{/Control}');
    unmount();

    renderShell();

    expect(panel()).toBeVisible();
  });

  it('Ctrl+/ mostra os atalhos de teclado', async () => {
    renderShell();

    await userEvent.keyboard('{Control>}/{/Control}');

    const sheet = await screen.findByRole('dialog', { name: 'Atalhos de teclado' });
    expect(within(sheet).getByText(/Abrir o terminal do projeto/)).toBeInTheDocument();
  });

  it('não tem violações estruturais de acessibilidade com o painel aberto', async () => {
    const { container } = renderShell();
    await userEvent.keyboard('{Control>}j{/Control}');

    await expectNoA11yViolations(container);
  });
});

describe('AppShell · item indisponível', () => {
  it('um item sem destino aparece desativado e diz o motivo', () => {
    render(
      <MemoryRouter>
        <NavEntry item={{ id: 'novo', label: 'Novidade', icon: <span />, unavailableReason: 'Em breve' }} />
      </MemoryRouter>
    );

    const item = screen.getByRole('button', { name: /Novidade/ });
    expect(item).toHaveAttribute('aria-disabled', 'true');
    expect(item).toHaveAccessibleDescription('Em breve');
  });
});

describe('AppShell · menu por perfil', () => {
  const names = () =>
    within(areas())
      .getAllByRole('link')
      .map((link) => link.getAttribute('aria-label'));

  it('só Qualidade: Início, Inteligência, Projetos (execuções), Qualidade, Conexões e Configurações', () => {
    saveUsageProfiles(['quality']);
    renderShell();
    expect(names()).toEqual(['Home', 'Inteligência', 'Projetos', 'Qualidade', 'Conexões', 'Configurações']);
  });

  it('só Gestão: Início, Inteligência, Projetos, Conexões e Configurações, sem a Qualidade', () => {
    saveUsageProfiles(['management']);
    renderShell();
    expect(names()).toEqual(['Home', 'Inteligência', 'Projetos', 'Conexões', 'Configurações']);
  });

  it('perfis combinados somam os menus sem repetir nenhuma área', () => {
    saveUsageProfiles(['quality', 'management']);
    renderShell();
    expect(names()).toEqual(['Home', 'Inteligência', 'Projetos', 'Qualidade', 'Conexões', 'Configurações']);
    expect(new Set(names()).size).toBe(names().length);
  });

  it('os três perfis mostram toda a navegação', () => {
    saveUsageProfiles(['engineering', 'quality', 'management']);
    renderShell();
    expect(names()).toEqual(['Home', 'Inteligência', 'Projetos', 'Qualidade', 'Conexões', 'Configurações']);
  });

  it('em Projetos cada perfil vê as suas telas, e a área abre numa delas', () => {
    const projects = () => within(areas()).getByRole('link', { name: 'Projetos' });

    saveUsageProfiles(['management']);
    const management = renderShell('/portfolio');
    expect(shownLabels(areaPanel('Projetos'))).toEqual(['Portfólio', 'Assistente']);
    expect(within(areaPanel('Projetos')).getAllByRole('link').map(labelOf)).toEqual([
      'Portfólio',
      'Assistente',
      'Andamento',
      'Relatório'
    ]);
    expect(projects()).toHaveAttribute('href', '/portfolio');
    management.unmount();

    saveUsageProfiles(['quality']);
    const quality = renderShell('/execucoes');
    expect(within(areaPanel('Projetos')).getAllByRole('link').map(labelOf)).toEqual(['Execuções']);
    expect(projects()).toHaveAttribute('href', '/execucoes');
    quality.unmount();

    saveUsageProfiles(['engineering']);
    renderShell('/ciclo');
    expect(shownLabels(areaPanel('Projetos'))).toEqual(['Ciclo de engenharia', 'Execuções', 'Infraestrutura']);
    expect(projects()).toHaveAttribute('href', '/projeto');
  });

  it('o uso de modelos está em Inteligência para todo perfil', () => {
    for (const profile of ['engineering', 'quality', 'management'] as const) {
      saveUsageProfiles([profile]);
      const { unmount } = renderShell('/uso-de-modelos');
      expect(within(areaPanel('Inteligência')).getByRole('link', { name: 'Uso de modelos' })).toHaveAttribute(
        'aria-current',
        'page'
      );
      unmount();
    }
  });

  it('dentro da área, as telas também seguem o perfil: Qualidade vê Avaliações, Engenharia fica sem elas', () => {
    saveUsageProfiles(['engineering']);
    const { unmount } = renderShell('/qualidade');
    const panel = () => screen.getByRole('navigation', { name: 'Qualidade' });
    expect(within(panel()).queryByRole('link', { name: /Avaliações do sistema/ })).not.toBeInTheDocument();
    expect(within(panel()).getByRole('link', { name: /Revisão de código/ })).toBeInTheDocument();
    unmount();

    saveUsageProfiles(['quality']);
    renderShell('/qualidade');
    expect(within(panel()).getByRole('link', { name: /Avaliações do sistema/ })).toBeInTheDocument();
  });

  it('trocar o perfil refaz o menu na hora, sem reiniciar', async () => {
    saveUsageProfiles(['management']);
    renderShell();
    expect(names()).not.toContain('Qualidade');
    act(() => {
      saveUsageProfiles(['management', 'engineering']);
    });
    expect(names()).toContain('Qualidade');
  });

  it('a dica com o nome da área aparece também pelo teclado', async () => {
    // O jsdom só dá `:focus-visible` ao primeiro foco da página; o navegador dá a todo foco vindo do teclado.
    const matches = Element.prototype.matches;
    const spy = vi.spyOn(Element.prototype, 'matches').mockImplementation(function (this: Element, selector: string) {
      return selector === ':focus-visible' ? this === document.activeElement : matches.call(this, selector);
    });
    try {
      const user = userEvent.setup();
      renderShell();
      act(() => within(areas()).getByRole('link', { name: 'Qualidade' }).focus());
      await user.tab();

      expect(within(areas()).getByRole('link', { name: 'Conexões' })).toHaveFocus();
      expect(await screen.findByRole('tooltip')).toHaveTextContent('Conexões');
    } finally {
      spy.mockRestore();
    }
  });
});
