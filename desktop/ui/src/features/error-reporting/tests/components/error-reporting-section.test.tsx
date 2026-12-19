import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import type { Reporter } from '../../domain/reporter';
import { ErrorReportingSection } from '../../components/error-reporting-section';

const sendConsentToHost = vi.fn().mockResolvedValue(undefined);
vi.mock('../../service/host-consent', () => ({ sendConsentToHost: (enabled: boolean) => sendConsentToHost(enabled) }));

function fakeReporter(overrides: Partial<Reporter> = {}): Reporter {
  return {
    available: true,
    isActive: () => false,
    enable: vi.fn().mockResolvedValue(true),
    disable: vi.fn().mockResolvedValue(undefined),
    report: vi.fn(),
    ...overrides
  };
}

const renderSection = (reporter: Reporter) =>
  render(
    <AppProviders>
      <ErrorReportingSection reporter={reporter} />
    </AppProviders>
  );

const checkbox = () => screen.getByRole('checkbox', { name: /Enviar relatórios de erro/ });

beforeEach(() => {
  window.localStorage.clear();
  vi.restoreAllMocks();
  sendConsentToHost.mockClear();
});

describe('Diagnóstico · envio de erros', () => {
  it('vem ligado, e diz o que é enviado, o que nunca é e que dá para desligar', async () => {
    renderSection(fakeReporter());

    expect(checkbox()).toBeChecked();
    expect(screen.getByText(/Ligado por padrão/)).toBeInTheDocument();
    expect(screen.getByText(/Você pode desligar quando quiser/)).toBeInTheDocument();
    expect(screen.getByText(/o motor, na próxima vez que você abrir o Spock Studio/)).toBeInTheDocument();
    await userEvent.click(screen.getByText('O que é enviado e o que nunca é'));
    expect(screen.getByText(/Chaves, senhas e tokens/)).toBeInTheDocument();
    expect(screen.getByText(/Nome de projeto, texto dos seus pedidos e conteúdo de arquivos/)).toBeInTheDocument();
  });

  it('desligar fecha o envio e guarda a escolha para as próximas aberturas', async () => {
    const reporter = fakeReporter();
    renderSection(reporter);

    await userEvent.click(checkbox());

    await waitFor(() => expect(checkbox()).not.toBeChecked());
    expect(reporter.disable).toHaveBeenCalledTimes(1);
    expect(window.localStorage.getItem('spock.errorReporting')).toBe('off');
    expect(sendConsentToHost).toHaveBeenCalledExactlyOnceWith(false);
  });

  it('quem desligou e volta a ligar inicia o envio de novo e guarda isso', async () => {
    window.localStorage.setItem('spock.errorReporting', 'off');
    const reporter = fakeReporter();
    renderSection(reporter);
    expect(checkbox()).not.toBeChecked();

    await userEvent.click(checkbox());

    await waitFor(() => expect(checkbox()).toBeChecked());
    expect(reporter.enable).toHaveBeenCalledTimes(1);
    expect(window.localStorage.getItem('spock.errorReporting')).toBe('on');
    expect(sendConsentToHost).toHaveBeenCalledExactlyOnceWith(true);
  });

  it('se ligar falha, nada fica ligado nem guardado, e a tela diz que nada foi enviado', async () => {
    window.localStorage.setItem('spock.errorReporting', 'off');
    renderSection(fakeReporter({ enable: vi.fn().mockRejectedValue(new Error('sem rede')) }));

    await userEvent.click(checkbox());

    expect(await screen.findByText(/Nada foi enviado; tente de novo/)).toBeInTheDocument();
    expect(checkbox()).not.toBeChecked();
    expect(window.localStorage.getItem('spock.errorReporting')).toBe('off');
    expect(sendConsentToHost).not.toHaveBeenCalled();
  });

  it('se desligar falha, a tela avisa, continua ligada e a pessoa pode tentar de novo', async () => {
    renderSection(fakeReporter({ disable: vi.fn().mockRejectedValue(new Error('x')) }));

    await userEvent.click(checkbox());

    expect(await screen.findByText(/Feche e abra o aplicativo/)).toBeInTheDocument();
    expect(checkbox()).toBeChecked();
    expect(window.localStorage.getItem('spock.errorReporting')).toBeNull();
    expect(sendConsentToHost).not.toHaveBeenCalled();
  });

  it('sem destino no build, diz isso e não deixa ligar', () => {
    renderSection(fakeReporter({ available: false }));

    expect(screen.getByText(/montada sem um destino para os relatórios, então nada é enviado/)).toBeInTheDocument();
    expect(checkbox()).toBeDisabled();
    expect(checkbox()).not.toBeChecked();
  });

  it('se o computador não guarda a escolha, o envio fica desligado e a tela explica por quê', () => {
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('cheio');
    });
    renderSection(fakeReporter());

    expect(screen.getByText(/não há como lembrar a sua escolha/)).toBeInTheDocument();
    expect(checkbox()).toBeDisabled();
    expect(checkbox()).not.toBeChecked();
  });

  it('não tem violação de acessibilidade, com a lista aberta', async () => {
    const { container } = renderSection(fakeReporter());
    const section = screen.getByRole('region', { name: 'Envio de erros' });
    await userEvent.click(within(section).getByText('O que é enviado e o que nunca é'));

    await expectNoA11yViolations(container);
  });
});
