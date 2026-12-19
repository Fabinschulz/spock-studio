import { render } from '@testing-library/react';
import { MemoryRouter, useLocation } from 'react-router';
import { vi } from 'vitest';

import { ProjectSelectionProvider } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';

import { ProjectPage } from '../../project-page';
import { project } from './project-engine';

function LocationProbe() {
  const location = useLocation();
  return (
    <output aria-label="rota">{`${location.pathname}${location.search} ${JSON.stringify(location.state)}`}</output>
  );
}

/** `route` é o endereço em que a tela abre (com `?aba=`, por exemplo); a rota atual fica numa saída `rota` para o teste ler. */
export const renderPage = (
  client: EngineClient,
  selected: typeof project | null = project,
  Screen: typeof ProjectPage = ProjectPage,
  route = '/'
) =>
  render(
    <AppProviders>
      <ProjectSelectionProvider picker={{ pick: vi.fn() }}>
        <MemoryRouter initialEntries={[route]}>
          <Screen client={client} project={selected} />
          <LocationProbe />
        </MemoryRouter>
      </ProjectSelectionProvider>
    </AppProviders>
  );
