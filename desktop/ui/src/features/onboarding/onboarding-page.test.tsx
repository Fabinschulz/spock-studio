import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { createMemoryRouter, RouterProvider } from 'react-router';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ProjectSelectionProvider } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { paths } from '@/shared/routing';
import { readOnboarding } from '@/shared/usage-profile';

import { OnboardingPage } from './onboarding-page';

vi.mock('@tauri-apps/api/core', () => ({ invoke: vi.fn().mockRejectedValue(new Error('sem host')) }));
vi.mock('@tauri-apps/api/event', () => ({ listen: vi.fn().mockResolvedValue(() => undefined) }));

// Fora do aplicativo o motor não responde: o onboarding precisa continuar andando mesmo assim.
const client = { request: vi.fn().mockRejectedValue(new Error('sem motor')) } as unknown as EngineClient;

function renderOnboarding() {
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

beforeEach(() => window.localStorage.clear());

describe('OnboardingPage', () => {
  it('passa pelas cinco etapas sem exigir nada e conclui com pendências, indo para o Início', async () => {
    const user = userEvent.setup();
    const router = renderOnboarding();

    expect(screen.getByRole('heading', { name: 'Como você vai usar o Spock' })).toBeInTheDocument();
    for (const title of [
      'Em que projeto você trabalha',
      'O que o Spock pode consultar',
      'Com que IA o Spock trabalha'
    ]) {
      await user.click(screen.getByRole('button', { name: 'Continuar' }));
      expect(screen.getByRole('heading', { name: title })).toBeInTheDocument();
    }
    await user.click(screen.getByRole('button', { name: 'Continuar' }));

    expect(screen.getByRole('heading', { name: 'Pronto para começar' })).toBeInTheDocument();
    expect(screen.getByText('Não escolhido: as sugestões ficam na ordem de sempre.')).toBeInTheDocument();
    expect(screen.getByText(/Dá para concluir assim/)).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Começar a usar' }));
    expect(await screen.findByText('Tela inicial')).toBeInTheDocument();
    expect(router.state.location.pathname).toBe(paths.home);
    expect(readOnboarding().finishedAt).not.toBeNull();
  });

  it('guarda o perfil escolhido e diz que ele não muda permissões', async () => {
    const user = userEvent.setup();
    renderOnboarding();

    expect(screen.getByText(/Não muda o que o Spock pode fazer/)).toBeInTheDocument();
    await user.click(screen.getByRole('radio', { name: 'Gestão e produto' }));
    expect(readOnboarding().profile).toBe('management');
  });

  it('"Terminar depois" conclui de qualquer etapa e não volta a aparecer sozinho', async () => {
    const user = userEvent.setup();
    const router = renderOnboarding();

    await user.click(screen.getByRole('button', { name: 'Terminar depois' }));
    expect(await screen.findByText('Tela inicial')).toBeInTheDocument();
    expect(router.state.location.pathname).toBe(paths.home);
    expect(readOnboarding().finishedAt).not.toBeNull();
  });

  it('sem resposta do motor, as conexões dizem que não deu para ler e deixam seguir', async () => {
    const user = userEvent.setup();
    renderOnboarding();

    await user.click(screen.getByRole('button', { name: 'Continuar' }));
    await user.click(screen.getByRole('button', { name: 'Continuar' }));

    expect(await screen.findByText(/Não foi possível ler as conexões agora/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Continuar' })).toBeEnabled();
  });
});
