import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { createMemoryRouter, RouterProvider } from 'react-router';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ProjectSelectionProvider } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { paths } from '@/shared/routing';
import { saveUsageProfiles } from '@/shared/usage-profile';

import { OnboardingPage } from '../onboarding-page';

vi.mock('@tauri-apps/api/core', () => ({ invoke: vi.fn().mockRejectedValue(new Error('sem host')) }));
vi.mock('@tauri-apps/api/event', () => ({ listen: vi.fn().mockResolvedValue(() => undefined) }));

// Fora do aplicativo o motor não responde: a configuração guiada precisa continuar andando mesmo assim.
const client = { request: vi.fn().mockRejectedValue(new Error('sem motor')) } as unknown as EngineClient;

function renderGuidedSetup() {
  const router = createMemoryRouter(
    [
      { path: paths.onboarding, element: <OnboardingPage client={client} /> },
      { path: paths.home, element: <p>Tela inicial</p> }
    ],
    { initialEntries: [paths.onboarding] }
  );
  render(
    <AppProviders>
      <ProjectSelectionProvider picker={{ pick: vi.fn() }}>
        <RouterProvider router={router} />
      </ProjectSelectionProvider>
    </AppProviders>
  );
  return router;
}

beforeEach(() => {
  window.localStorage.clear();
  saveUsageProfiles(['engineering', 'management']);
});

describe('OnboardingPage (configuração guiada)', () => {
  it('passa pelas quatro etapas sem exigir nada e conclui com pendências, indo para o Início', async () => {
    const user = userEvent.setup();
    const router = renderGuidedSetup();

    expect(screen.getByRole('heading', { name: 'Em que projeto você trabalha' })).toBeInTheDocument();
    for (const title of ['O que o Spock pode consultar', 'Com que IA o Spock trabalha']) {
      await user.click(screen.getByRole('button', { name: 'Continuar' }));
      expect(screen.getByRole('heading', { name: title })).toBeInTheDocument();
    }
    await user.click(screen.getByRole('button', { name: 'Continuar' }));

    expect(screen.getByRole('heading', { name: 'Pronto para começar' })).toBeInTheDocument();
    expect(screen.getByText('Engenharia e Gestão')).toBeInTheDocument();
    expect(screen.getByText(/Dá para concluir assim/)).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Começar a usar' }));
    expect(await screen.findByText('Tela inicial')).toBeInTheDocument();
    expect(router.state.location.pathname).toBe(paths.home);
  });

  it('não pergunta o perfil: ele é a escolha da primeira abertura', () => {
    renderGuidedSetup();
    expect(screen.queryByRole('checkbox', { name: 'Gestão' })).not.toBeInTheDocument();
    expect(screen.queryByRole('radio')).not.toBeInTheDocument();
  });

  it('"Terminar depois" volta ao Início de qualquer etapa', async () => {
    const user = userEvent.setup();
    const router = renderGuidedSetup();

    await user.click(screen.getByRole('button', { name: 'Terminar depois' }));
    expect(await screen.findByText('Tela inicial')).toBeInTheDocument();
    expect(router.state.location.pathname).toBe(paths.home);
  });

  it('sem resposta do motor, as conexões dizem que não deu para ler e deixam seguir', async () => {
    const user = userEvent.setup();
    renderGuidedSetup();

    await user.click(screen.getByRole('button', { name: 'Continuar' }));

    expect(await screen.findByText(/Não foi possível ler as conexões agora/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Continuar' })).toBeEnabled();
  });
});
