import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { describe, expect, it, vi } from 'vitest';

import { AppProviders, PageTabsProvider } from '@/shared/components';
import { ContentAreaProvider } from '@/shared/hooks';
import { expectNoA11yViolations } from '@/test/a11y';

import { JourneyFrame } from '../../../components/journey-frame/journey-frame';

/** A área de conteúdo do shell, com a largura que o teste quiser (o jsdom não faz layout). */
function contentArea(width: number) {
  const element = document.createElement('main');
  Object.defineProperty(element, 'clientWidth', { configurable: true, get: () => width });
  return { current: element };
}

function renderFrame(props: Partial<React.ComponentProps<typeof JourneyFrame>> = {}, areaWidth = 600) {
  return render(
    <AppProviders>
      <MemoryRouter>
        <ContentAreaProvider value={contentArea(areaWidth)}>
          <JourneyFrame
            step="review"
            panel={
              <>
                <p>resumo</p>
                <button type="button">dentro do painel</button>
              </>
            }
            {...props}
          >
            <p>conteúdo da etapa</p>
          </JourneyFrame>
        </ContentAreaProvider>
      </MemoryRouter>
    </AppProviders>
  );
}

const toggle = () => screen.getByRole('button', { name: /painel de contexto/ });

describe('JourneyFrame · abas do item do menu', () => {
  it('mostra as abas que o shell informa, para ir às outras telas do mesmo item', () => {
    render(
      <AppProviders>
        <MemoryRouter initialEntries={['/configurar']}>
          <PageTabsProvider
            value={{
              label: 'Regras e assistentes',
              tabs: [
                { label: 'Estado e revisões', to: '/projeto/harness' },
                { label: 'Configurar', to: '/configurar' }
              ]
            }}
          >
            <JourneyFrame step="review">
              <p>conteúdo da etapa</p>
            </JourneyFrame>
          </PageTabsProvider>
        </MemoryRouter>
      </AppProviders>
    );

    const tabs = screen.getByRole('navigation', { name: 'Seções de Regras e assistentes' });
    expect(within(tabs).getByRole('link', { name: 'Configurar' })).toHaveAttribute('aria-current', 'page');
    expect(within(tabs).getByRole('link', { name: 'Estado e revisões' })).toHaveAttribute('href', '/projeto/harness');
  });
});

describe('JourneyFrame · stepper', () => {
  it('com onSelectStep, volta a uma etapa concluída; a atual e as futuras não são controles', async () => {
    const onSelectStep = vi.fn();
    renderFrame({ onSelectStep });
    const steps = screen.getByRole('list', { name: 'Etapas da configuração' });

    const buttons = within(steps).getAllByRole('button');
    expect(buttons.map((button) => button.getAttribute('aria-label'))).toEqual([
      'Voltar para a etapa Projeto',
      'Voltar para a etapa Ambiente de IA'
    ]);
    await userEvent.click(buttons[1]!);

    expect(onSelectStep).toHaveBeenCalledExactlyOnceWith('model');
  });

  it('sem onSelectStep, o stepper só informa: nenhuma etapa é controle', () => {
    renderFrame();

    expect(within(screen.getByRole('list', { name: 'Etapas da configuração' })).queryByRole('button')).toBeNull();
  });
});

describe('JourneyFrame · painel de contexto', () => {
  it('abrir pelo botão leva o foco ao painel; Esc o fecha e devolve o foco ao botão', async () => {
    renderFrame();
    await userEvent.click(toggle());

    const panel = screen.getByRole('complementary', { name: 'Contexto da configuração' });
    expect(panel).toHaveFocus();

    await userEvent.keyboard('{Escape}');

    expect(screen.queryByRole('complementary', { name: 'Contexto da configuração' })).not.toBeInTheDocument();
    expect(toggle()).toHaveFocus();
    expect(toggle()).toHaveAttribute('aria-expanded', 'false');
  });

  it('Esc também fecha de um controle de dentro do painel', async () => {
    renderFrame();
    await userEvent.click(toggle());

    await userEvent.click(screen.getByRole('button', { name: 'dentro do painel' }));
    await userEvent.keyboard('{Escape}');

    expect(screen.queryByRole('complementary', { name: 'Contexto da configuração' })).not.toBeInTheDocument();
    expect(toggle()).toHaveFocus();
  });

  it('Esc fora do painel não o fecha', async () => {
    renderFrame();
    await userEvent.click(toggle());

    await userEvent.click(screen.getByText('conteúdo da etapa'));
    await userEvent.keyboard('{Escape}');

    expect(screen.getByRole('complementary', { name: 'Contexto da configuração' })).toBeInTheDocument();
  });

  it('nasce fechado mesmo quando cabe ao lado do conteúdo', () => {
    renderFrame({}, 1100);

    expect(screen.queryByRole('complementary', { name: 'Contexto da configuração' })).not.toBeInTheDocument();
    expect(toggle()).toHaveAttribute('aria-expanded', 'false');
  });

  it('nasce fechado quando cobriria o conteúdo, mesmo numa janela larga', () => {
    // A janela pode ser larga e a área de conteúdo estreita: o menu da área e o painel de atividade também ocupam largura.
    renderFrame({}, 900);

    expect(screen.queryByRole('complementary', { name: 'Contexto da configuração' })).not.toBeInTheDocument();
    expect(toggle()).toHaveAttribute('aria-expanded', 'false');
  });

  it('quando cabe ao lado, a pessoa pode abrir e fechar o painel', async () => {
    renderFrame({}, 1100);

    await userEvent.click(toggle());
    expect(screen.getByRole('complementary', { name: 'Contexto da configuração' })).toBeInTheDocument();

    await userEvent.click(toggle());
    expect(screen.queryByRole('complementary', { name: 'Contexto da configuração' })).not.toBeInTheDocument();
  });

  it('fechar e abrir de novo leva o foco ao painel outra vez', async () => {
    renderFrame();
    await userEvent.click(toggle());
    await userEvent.click(toggle());
    expect(screen.queryByRole('complementary')).not.toBeInTheDocument();

    await userEvent.click(toggle());

    expect(screen.getByRole('complementary', { name: 'Contexto da configuração' })).toHaveFocus();
  });

  it('não tem violações estruturais de acessibilidade com o painel aberto', async () => {
    const { container } = renderFrame({ onSelectStep: () => undefined });
    await userEvent.click(toggle());

    await expectNoA11yViolations(container);
  });

  it('aceita Como funciona expandido e glance da etapa', () => {
    renderFrame({
      details: <p>Cinco etapas sem gravar antes da aprovacao.</p>,
      glance: <div role="status">Resumo da etapa</div>
    });

    expect(screen.getByText('Como funciona')).toBeInTheDocument();
    expect(screen.getByRole('status')).toHaveTextContent('Resumo da etapa');
  });
});
