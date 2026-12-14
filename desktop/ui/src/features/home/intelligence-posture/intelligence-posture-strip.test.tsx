import { render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { describe, expect, it } from 'vitest';

import { IntelligencePostureStrip } from './intelligence-posture-strip';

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

    const region = screen.getByRole('list', { name: 'Postura da inteligência' });
    expect(region).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Para revisar: 2' })).toHaveAttribute('href', '/para-revisar');
    expect(screen.getByRole('link', { name: 'Em andamento: 1' })).toHaveAttribute('href', '/execucoes');
  });
});
