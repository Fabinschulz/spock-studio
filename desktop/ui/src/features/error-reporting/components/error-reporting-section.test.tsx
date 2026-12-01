import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import type { Reporter } from '../domain/reporter';
import { ErrorReportingSection } from './error-reporting-section';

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

beforeEach(() => window.localStorage.clear());

describe('Diagnóstico · envio de erros', () => {
  it('começa desligado, e diz o que é enviado e o que nunca é', async () => {
    renderSection(fakeReporter());

    expect(checkbox()).not.toBeChecked();
    expect(screen.getByText(/Opcional e desligado por padrão/)).toBeInTheDocument();
    await userEvent.click(screen.getByText('O que é enviado e o que nunca é'));
    expect(screen.getByText(/Chaves, senhas e tokens/)).toBeInTheDocument();
    expect(screen.getByText(/Nome de projeto, texto dos seus pedidos e conteúdo de arquivos/)).toBeInTheDocument();
  });

  it('ligar inicia o envio e guarda a escolha para a próxima abertura', async () => {
    const reporter = fakeReporter();
    renderSection(reporter);

    await userEvent.click(checkbox());

    await waitFor(() => expect(checkbox()).toBeChecked());
    expect(reporter.enable).toHaveBeenCalledTimes(1);
    expect(window.localStorage.getItem('spock.errorReporting')).toBe('on');
  });

  it('desligar fecha o envio e guarda que está desligado', async () => {
    window.localStorage.setItem('spock.errorReporting', 'on');
    const reporter = fakeReporter();
    renderSection(reporter);
    expect(checkbox()).toBeChecked();

    await userEvent.click(checkbox());

    await waitFor(() => expect(checkbox()).not.toBeChecked());
    expect(reporter.disable).toHaveBeenCalledTimes(1);
    expect(window.localStorage.getItem('spock.errorReporting')).toBe('off');
  });

  it('se ligar falha, nada fica ligado nem guardado, e a tela diz que nada foi enviado', async () => {
    const reporter = fakeReporter({ enable: vi.fn().mockRejectedValue(new Error('sem rede')) });
    renderSection(reporter);

    await userEvent.click(checkbox());

    expect(await screen.findByText(/Nada foi enviado; tente de novo/)).toBeInTheDocument();
    expect(checkbox()).not.toBeChecked();
    expect(window.localStorage.getItem('spock.errorReporting')).toBeNull();
  });

  it('se desligar falha, a tela avisa e a pessoa pode tentar de novo', async () => {
    window.localStorage.setItem('spock.errorReporting', 'on');
    renderSection(fakeReporter({ disable: vi.fn().mockRejectedValue(new Error('x')) }));

    await userEvent.click(checkbox());

    expect(await screen.findByText(/Feche e abra o aplicativo/)).toBeInTheDocument();
    expect(checkbox()).toBeChecked();
  });

  it('sem destino no build, diz isso e não deixa ligar, mesmo com uma preferência antiga guardada', () => {
    window.localStorage.setItem('spock.errorReporting', 'on');
    renderSection(fakeReporter({ available: false }));

    expect(screen.getByText(/montada sem um destino para os relatórios, então nada é enviado/)).toBeInTheDocument();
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
