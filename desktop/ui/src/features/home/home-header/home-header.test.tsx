import { render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { describe, expect, it } from 'vitest';

import { ConversationWelcome, HomeHeader } from './home-header';

describe('HomeHeader · barra compacta', () => {
  it('leva o seletor de projeto, o título da conversa e as ações', () => {
    render(
      <MemoryRouter>
        <HomeHeader
          project={<button type="button">loja-api</button>}
          conversationTitle="Riscos da migração"
          actions={<button type="button">Conversas</button>}
        />
      </MemoryRouter>
    );

    expect(screen.getByRole('button', { name: 'loja-api' })).toBeInTheDocument();
    expect(screen.getByText('Riscos da migração')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Conversas' })).toBeInTheDocument();
    expect(screen.queryByRole('heading', { level: 1 })).not.toBeInTheDocument();
  });
});

describe('ConversationWelcome · conversa vazia', () => {
  it('convida ao pedido com o contexto do projeto', () => {
    render(<ConversationWelcome projectName="loja-api" />);

    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('O que vamos construir hoje?');
    expect(screen.getByText(/O Spock usa o contexto de loja-api/)).toBeInTheDocument();
  });

  it('sem projeto, convida a abrir um', () => {
    render(<ConversationWelcome projectName={null} />);

    expect(screen.getByText(/Abra um projeto para pedir com contexto/)).toBeInTheDocument();
  });
});
