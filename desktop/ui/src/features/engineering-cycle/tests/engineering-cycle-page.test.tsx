import { cleanup, render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { afterEach, describe, expect, it, vi } from 'vitest';

import { ProjectSelectionProvider } from '@/features/project-selection';
import { AppProviders } from '@/shared/components';

import { baseTask, fakeCycleEngine } from '@/test/cycle-engine';

import { EngineeringCyclePage } from '../engineering-cycle-page';

afterEach(cleanup);

const project = { projectId: 'p-000000000001', displayName: 'loja', displayPath: '~', recentId: 'r-1' };

describe('EngineeringCyclePage', () => {
  it('sem projeto aberto, pede o projeto e não lê o motor', () => {
    const engine = fakeCycleEngine();
    render(
      <AppProviders>
        <ProjectSelectionProvider picker={{ pick: vi.fn() }}>
          <MemoryRouter>
            <EngineeringCyclePage client={engine.client} project={null} taskKey={null} />
          </MemoryRouter>
        </ProjectSelectionProvider>
      </AppProviders>
    );

    expect(screen.getByRole('heading', { level: 1, name: 'Ciclo de engenharia' })).toBeInTheDocument();
    expect(screen.getByText('Engenharia')).toBeVisible();
    expect(engine.calls).toEqual([]);
  });

  it('sem chave, mostra a visão geral das tarefas', async () => {
    const engine = fakeCycleEngine();
    render(
      <MemoryRouter>
        <EngineeringCyclePage client={engine.client} project={project} taskKey={null} />
      </MemoryRouter>
    );

    expect(await screen.findByRole('table')).toBeInTheDocument();
    expect(screen.getByText('Engenharia (loja)')).toBeVisible();
  });

  it('com a chave de uma tarefa, mostra o detalhe dela', async () => {
    const engine = fakeCycleEngine();
    render(
      <MemoryRouter>
        <EngineeringCyclePage client={engine.client} project={project} taskKey={baseTask.key} />
      </MemoryRouter>
    );

    expect(await screen.findByRole('heading', { level: 1, name: `Ciclo de ${baseTask.key}` })).toBeInTheDocument();
  });
});
