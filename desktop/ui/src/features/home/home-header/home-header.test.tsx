import { render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { describe, expect, it } from 'vitest';

import { HomeHeader } from './home-header';

describe('HomeHeader · identidade e contexto', () => {
  it('mostra projeto aberto e o convite ao pedido', () => {
    render(
      <MemoryRouter>
        <HomeHeader projectName="loja-api" projectPath="~\\loja-api" />
      </MemoryRouter>
    );

    expect(screen.getByText('loja-api')).toBeInTheDocument();
    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('O que você quer realizar?');
    expect(screen.getByText(/A faixa abaixo mostra/)).toBeInTheDocument();
    expect(screen.getByText('Como funcionam pedidos e aprovações')).toBeInTheDocument();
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
});
