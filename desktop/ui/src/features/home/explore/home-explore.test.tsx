import { render, screen, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { describe, expect, it } from 'vitest';

import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { visibleScreens, type HomeArea } from './home-areas';
import { HomeExplore } from './home-explore';

const areas: readonly HomeArea[] = [
  {
    id: 'project',
    label: 'Projeto',
    description: 'O projeto aberto.',
    to: '/projeto',
    icon: null,
    screens: [
      { id: 'summary', label: 'Resumo do projeto', to: '/projeto', icon: null, needsProject: true },
      { id: 'infra', label: 'Infraestrutura', to: '/infraestrutura', icon: null }
    ]
  },
  {
    id: 'work',
    label: 'Trabalho',
    description: 'O que está em andamento.',
    to: '/pedido',
    icon: null,
    screens: [{ id: 'requests', label: 'Pedidos', to: '/pedido', icon: null }]
  }
];

function renderExplore(hasProject: boolean) {
  return render(
    <AppProviders>
      <MemoryRouter>
        <HomeExplore areas={areas} hasProject={hasProject} />
      </MemoryRouter>
    </AppProviders>
  );
}

describe('visibleScreens', () => {
  it('sem projeto esconde as telas que dependem dele e conta quantas ficaram de fora', () => {
    const { available, hidden } = visibleScreens(areas[0]!, false);
    expect(available.map((screen) => screen.id)).toEqual(['infra']);
    expect(hidden).toBe(1);
  });

  it('com projeto mostra todas', () => {
    expect(visibleScreens(areas[0]!, true)).toMatchObject({
      hidden: 0,
      available: [{ id: 'summary' }, { id: 'infra' }]
    });
  });
});

describe('Explorar o Spock', () => {
  it('lista cada área com as telas dela, como links', () => {
    renderExplore(true);

    const project = screen.getByRole('navigation', { name: 'Projeto' });
    expect(within(project).getByRole('link', { name: 'Projeto' })).toHaveAttribute('href', '/projeto');
    expect(within(project).getByRole('link', { name: 'Resumo do projeto' })).toBeInTheDocument();
    expect(within(project).getByRole('link', { name: 'Infraestrutura' })).toHaveAttribute('href', '/infraestrutura');
    expect(
      within(screen.getByRole('navigation', { name: 'Trabalho' })).getByRole('link', { name: 'Pedidos' })
    ).toBeInTheDocument();
  });

  it('sem projeto avisa quantas telas aparecem depois de abrir um', () => {
    renderExplore(false);

    const project = screen.getByRole('navigation', { name: 'Projeto' });
    expect(within(project).queryByRole('link', { name: 'Resumo do projeto' })).not.toBeInTheDocument();
    expect(within(project).getByText('Mais 1 tela depois de abrir um projeto.')).toBeInTheDocument();
  });

  it('não desenha nada quando não há áreas', () => {
    const { container } = render(
      <MemoryRouter>
        <HomeExplore areas={[]} hasProject />
      </MemoryRouter>
    );
    expect(container).toBeEmptyDOMElement();
  });

  it('não tem violações de acessibilidade', async () => {
    const { container } = renderExplore(true);
    await expectNoA11yViolations(container);
  });
});
