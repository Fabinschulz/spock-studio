import { render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { describe, expect, it } from 'vitest';

import { IntelligencePostureStrip } from '../../../components/intelligence-posture/intelligence-posture-strip';

describe('IntelligencePostureStrip', () => {
  it('mostra postura compacta com atalhos para revisão e execuções', () => {
    render(
      <MemoryRouter>
        <IntelligencePostureStrip
          projectOpen
          facts={{
            harness: true,
            model: true,
            agent: false,
            connections: true,
            awaitingApproval: 2,
            running: 1
          }}
        />
      </MemoryRouter>
    );

    const region = screen.getByRole('list', { name: 'Situação do projeto' });
    expect(region).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Para revisar: 2' })).toHaveAttribute('href', '/para-revisar');
    expect(screen.getByRole('link', { name: 'Em andamento: 1' })).toHaveAttribute('href', '/execucoes');
  });

  it('mostra o progresso dos primeiros passos com o número e o atalho do próximo', () => {
    render(
      <MemoryRouter>
        <IntelligencePostureStrip
          projectOpen
          facts={{ harness: false, model: null, agent: null, connections: null }}
          setupProgress={{ done: 1, total: 4, to: '/configurar' }}
        />
      </MemoryRouter>
    );

    expect(screen.getByRole('link', { name: 'Primeiros passos: 1/4' })).toHaveAttribute('href', '/configurar');
  });
});
