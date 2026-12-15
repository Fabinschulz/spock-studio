import offFixture from '@contracts/fixtures/golden/repo-autocleanup-off.json';
import ranFixture from '@contracts/fixtures/golden/repo-autocleanup-ran.json';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';

import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';

import { AutoCleanupCard } from './auto-cleanup-card';

type Params = Record<string, unknown>;

// Um motor que guarda a escolha como o de verdade: responde com as fixtures que ele gerou.
function fakeEngine() {
  const calls: Params[] = [];
  let state: Record<string, unknown> = offFixture.autoCleanup;
  const client = {
    async request(method: string, params: Params, schema: { parse: (value: unknown) => unknown }) {
      if (method !== 'repo.autocleanup') throw new Error(`sem resposta para ${method}`);
      calls.push(params);
      if (params.enabled !== undefined)
        state = { ...state, settings: { ...(state.settings as object), enabled: params.enabled } };
      return schema.parse({ autoCleanup: state });
    },
    async onEvent() {
      return () => undefined;
    }
  } as unknown as EngineClient;
  return { client, calls, showLastRun: () => (state = ranFixture.autoCleanup) };
}

describe('AutoCleanupCard', () => {
  it('nasce desligada, sem limpeza feita, e ligar manda só a escolha (não roda nada)', async () => {
    const engine = fakeEngine();
    render(
      <AppProviders>
        <AutoCleanupCard client={engine.client} />
      </AppProviders>
    );

    const card = within(await screen.findByTestId('auto-cleanup'));
    expect(await card.findByRole('checkbox', { name: 'Desligada' })).not.toBeChecked();
    expect(card.getByTestId('auto-cleanup-last')).toHaveTextContent('Ainda não rodou.');

    await userEvent.setup().click(card.getByRole('checkbox', { name: 'Desligada' }));

    await waitFor(() => expect(card.getByRole('checkbox', { name: 'Ligada' })).toBeChecked());
    expect(engine.calls.at(-1)).toEqual({ enabled: true });
    expect(engine.calls.some((params) => params.run)).toBe(false);
  });

  it('mostra o que a última limpeza fez', async () => {
    const engine = fakeEngine();
    engine.showLastRun();
    render(
      <AppProviders>
        <AutoCleanupCard client={engine.client} />
      </AppProviders>
    );

    expect(await screen.findByTestId('auto-cleanup-last')).toHaveTextContent('1 ambiente saiu (spock/app-1-segura)');
  });
});
