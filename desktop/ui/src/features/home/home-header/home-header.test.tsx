import { render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { describe, expect, it } from 'vitest';

import { HomeHeader } from './home-header';

describe('HomeHeader · indicadores do Workspace', () => {
  it('mostra Harness, modelo e conexões como atalhos de leitura', () => {
    render(
      <MemoryRouter>
        <HomeHeader projectName="loja-api" facts={{ harness: false, model: true, agent: false, connections: false }} />
      </MemoryRouter>
    );

    const region = screen.getByRole('list', { name: 'Estado da inteligência' });
    expect(region).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Harness: Não configurado' })).toHaveAttribute('href', '/configurar');
    expect(screen.getByRole('link', { name: 'Modelo: Provedor' })).toHaveAttribute('href', '/conexoes/modelos');
    expect(screen.getByRole('link', { name: 'Conexões: Nenhuma' })).toHaveAttribute('href', '/integracoes');
  });

  it('sem projeto, só o modelo aparece', () => {
    render(
      <MemoryRouter>
        <HomeHeader facts={{ harness: null, model: false, agent: true, connections: null }} />
      </MemoryRouter>
    );

    expect(screen.queryByRole('link', { name: /Harness:/ })).not.toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Modelo: Agente' })).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: /Conexões:/ })).not.toBeInTheDocument();
  });
});
