import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, useLocation } from 'react-router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { EngineError, type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';
import { fakeHubEngine as fakeEngine } from '@/test/fake-hub-engine';

import { ConnectionsHubPage } from '../connections-hub-page';

// Seis dias depois das conexões de serviço e um depois das de nuvem: nada é antigo, e os "há N dias" são estáveis.
const NOW = new Date('2026-11-16T12:00:00Z');

function Where() {
  const location = useLocation();
  return <output aria-label="endereço">{location.pathname + location.search}</output>;
}

const page = (client: EngineClient) => (
  <AppProviders>
    <MemoryRouter>
      <Where />
      <ConnectionsHubPage client={client} />
    </MemoryRouter>
  </AppProviders>
);

beforeEach(() => {
  // Só a data: o relógio de verdade segue, e as esperas da tela e do userEvent não travam.
  vi.useFakeTimers({ toFake: ['Date'] });
  vi.setSystemTime(NOW);
});
afterEach(() => vi.useRealTimers());

describe('Conexões · visão geral', () => {
  it('«Conectar» no cartão disponível leva a Serviços ou Nuvem já com o formulário dele pedido', async () => {
    render(page(fakeEngine().client));
    await screen.findByRole('heading', { level: 2, name: 'Precisam de atenção (2)' });
    for (const summary of document.querySelectorAll('summary')) {
      if (summary.textContent?.startsWith('Disponíveis')) await userEvent.click(summary);
    }

    const connect = (await screen.findAllByRole('button', { name: /^Conectar / }))[0]!;
    expect(connect.tagName).toBe('BUTTON');
    await userEvent.click(connect);

    expect(screen.getByLabelText('endereço').textContent).toMatch(/^\/(integracoes|cloud)\?conectar=[a-z0-9_-]+$/);
  });

  it('o título é o nome que o menu dá à tela, e as conexões vêm agrupadas pela urgência', async () => {
    render(page(fakeEngine().client));

    expect(await screen.findByRole('heading', { level: 1, name: 'Visão geral' })).toBeInTheDocument();
    expect(await screen.findByRole('heading', { level: 2, name: 'Precisam de atenção (2)' })).toBeInTheDocument();
    // Com atenção à vista, conectadas e disponíveis ficam recolhidas (summary, não heading).
    const summaries = [...document.querySelectorAll('summary')].map((node) => node.textContent);
    expect(summaries).toEqual(expect.arrayContaining(['Conectadas (4)', 'Disponíveis para conectar (4)']));
    expect(screen.queryByRole('heading', { level: 2, name: 'Conectadas (4)' })).not.toBeInTheDocument();
    expect(screen.getByText(/10 disponíveis/)).toBeInTheDocument();
    expect(screen.getByText(/2 precisam de atenção/)).toBeInTheDocument();
  });

  it('abrir uma conexão com falha explica o que houve e o que fazer, e guarda o técnico para o suporte', async () => {
    render(page(fakeEngine().client));
    const card = await screen.findByRole('button', { name: /Google dev/ });

    await userEvent.click(card);

    const detail = await screen.findByRole('complementary', { name: 'Detalhe de Google dev' });
    expect(within(detail).getByRole('heading', { name: 'Google dev' })).toHaveFocus();
    expect(within(detail).getByText('Este computador não está autenticado na conta de nuvem.')).toBeInTheDocument();
    // A mensagem do motor aparece como "o que fazer" e de novo, inteira, no detalhe técnico.
    expect(within(detail).getAllByText(/Rode gcloud auth application-default login/)).toHaveLength(2);
    expect(within(detail).getByText('Detalhe técnico')).toBeInTheDocument();
    expect(within(detail).getByRole('link', { name: 'Abrir em Nuvem' })).toHaveAttribute('href', '/cloud');
    expect(card).toHaveAttribute('aria-expanded', 'true');
  });

  it('Esc fecha o detalhe e devolve o foco ao cartão que o abriu', async () => {
    render(page(fakeEngine().client));
    const card = await screen.findByRole('button', { name: /Google dev/ });
    await userEvent.click(card);
    await screen.findByRole('complementary', { name: 'Detalhe de Google dev' });

    await userEvent.keyboard('{Escape}');

    expect(screen.queryByRole('complementary')).not.toBeInTheDocument();
    expect(card).toHaveFocus();
    expect(card).toHaveAttribute('aria-expanded', 'false');
  });

  it('"Conferir agora" confere só aquela conexão e relê o estado', async () => {
    const engine = fakeEngine();
    render(page(engine.client));
    await userEvent.click(await screen.findByRole('button', { name: /Google dev/ }));
    const detail = await screen.findByRole('complementary', { name: 'Detalhe de Google dev' });

    await userEvent.click(within(detail).getByRole('button', { name: 'Conferir agora' }));

    await waitFor(() =>
      expect(engine.calls.filter((call) => call.method === 'cloud.validate').map((call) => call.params)).toEqual([
        { connectionId: 'cloud-1a2b3c4d5e6f' }
      ])
    );
    await waitFor(() => expect(engine.calls.filter((call) => call.method === 'cloud.list')).toHaveLength(2));
  });

  it('"Conferir todas" confere cada conexão conectada e nenhuma que ainda não existe', async () => {
    const engine = fakeEngine();
    render(page(engine.client));

    await userEvent.click(await screen.findByRole('button', { name: 'Conferir todas' }));

    await waitFor(() => expect(engine.calls.filter((call) => call.method === 'model.test')).toHaveLength(1));
    const tested = (method: string) => engine.calls.filter((call) => call.method === method).length;
    expect(tested('connection.test')).toBe(2);
    expect(tested('cloud.validate')).toBe(3);
    expect(engine.calls.find((call) => call.method === 'model.test')?.params).toEqual({ provider: 'openai' });
  });

  it('o filtro por estado e a busca mostram só o que combina, e limpar volta tudo', async () => {
    render(page(fakeEngine().client));
    await screen.findByRole('heading', { level: 2, name: 'Precisam de atenção (2)' });

    await userEvent.click(screen.getByRole('button', { name: 'Precisam de atenção 2' }));
    expect(screen.getAllByRole('listitem').filter((item) => within(item).queryByRole('button'))).toHaveLength(2);

    await userEvent.type(screen.getByLabelText('Buscar conexões'), 'inexistente');
    const clear = await screen.findByRole('button', { name: 'Limpar filtros' });
    expect(screen.getByText(/Nenhuma conexão combina/)).toBeInTheDocument();

    await userEvent.click(clear);
    expect(await screen.findByRole('heading', { level: 2, name: 'Precisam de atenção (2)' })).toBeInTheDocument();
    expect(screen.getByText('Disponíveis para conectar (4)').closest('summary')).toBeTruthy();
  });

  it('uma fonte que o motor não respondeu é dita, e o resto continua inteiro', async () => {
    render(
      page(
        fakeEngine({
          'cloud.list': () => {
            throw new EngineError('CLOUD_UNAVAILABLE', 'sem resposta');
          }
        }).client
      )
    );

    expect(await screen.findByText(/Faltou ler: Nuvem/)).toBeInTheDocument();
    expect(await screen.findByRole('button', { name: /GitHub da equipe/ })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Google dev/ })).not.toBeInTheDocument();
  });

  it('sem nenhuma fonte, a tela diz que não conseguiu ler e oferece tentar de novo', async () => {
    const fail = () => {
      throw new EngineError('ENGINE_STOPPED', 'O motor parou.');
    };
    render(
      page(
        fakeEngine({
          'integration.catalog': fail,
          'cloud.catalog': fail,
          'model.connection': fail
        }).client
      )
    );

    expect(await screen.findByRole('button', { name: /Tentar de novo/ })).toBeInTheDocument();
  });

  it('não tem violação de acessibilidade, com o detalhe aberto', async () => {
    const { container } = render(page(fakeEngine().client));
    await userEvent.click(await screen.findByRole('button', { name: /Google dev/ }));
    await screen.findByRole('complementary', { name: 'Detalhe de Google dev' });

    await expectNoA11yViolations(container);
  });
});
