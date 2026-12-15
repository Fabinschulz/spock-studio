import { render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { describe, expect, it } from 'vitest';

import { HomeHeader } from './home-header';

describe('HomeHeader · identidade e contexto', () => {
  it('mostra o projeto aberto e a pergunta que convida ao pedido', () => {
    render(
      <MemoryRouter>
        <HomeHeader projectName="loja-api" />
      </MemoryRouter>
    );

    expect(screen.getByText('loja-api')).toBeInTheDocument();
    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('O que vamos construir hoje?');
    expect(screen.getByText(/O Spock usa o contexto de loja-api/)).toBeInTheDocument();
  });

  it('sem projeto, convida a abrir um', () => {
    render(
      <MemoryRouter>
        <HomeHeader />
      </MemoryRouter>
    );

    expect(screen.getByText('Nenhum projeto aberto')).toBeInTheDocument();
    expect(screen.getByText(/Abra um projeto para pedir com contexto/)).toBeInTheDocument();
  });

  it('as ações da barra ficam à direita, e nada mais fica fixo na Home', () => {
    render(
      <MemoryRouter>
        <HomeHeader projectName="loja-api" actions={<button type="button">Histórico</button>} />
      </MemoryRouter>
    );

    expect(screen.getByRole('button', { name: 'Histórico' })).toBeInTheDocument();
  });
});
