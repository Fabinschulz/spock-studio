import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, useLocation } from 'react-router';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import type { Reporter } from '../../domain/reporter';
import { ErrorReportingNotice } from '../../components/error-reporting-notice';

const reporter = (available = true): Reporter => ({
  available,
  isActive: () => false,
  enable: vi.fn().mockResolvedValue(true),
  disable: vi.fn().mockResolvedValue(undefined),
  report: vi.fn()
});

function Where() {
  return <p data-testid="where">{useLocation().pathname}</p>;
}

const renderNotice = (value: Reporter) =>
  render(
    <AppProviders>
      <MemoryRouter>
        <ErrorReportingNotice reporter={value} />
        <Where />
      </MemoryRouter>
    </AppProviders>
  );

beforeEach(() => window.localStorage.clear());

describe('Início · aviso do envio de erros', () => {
  it('na primeira abertura, avisa o que é enviado e que dá para desligar', async () => {
    const { container } = renderNotice(reporter());

    expect(screen.getByText('Relatórios de erro anônimos')).toBeInTheDocument();
    expect(screen.getByText(/sem chaves, caminhos de pasta, nomes de projeto nem o que você pede/)).toBeInTheDocument();
    await expectNoA11yViolations(container);
  });

  it('"Entendi" dispensa o aviso, e ele não volta', async () => {
    const first = renderNotice(reporter());

    await userEvent.click(screen.getByRole('button', { name: 'Entendi' }));

    expect(screen.queryByText('Relatórios de erro anônimos')).not.toBeInTheDocument();
    expect(window.localStorage.getItem('spock.errorReporting.notice')).toBe('seen');
    first.unmount();
    renderNotice(reporter());
    expect(screen.queryByText('Relatórios de erro anônimos')).not.toBeInTheDocument();
  });

  it('o link leva ao Diagnóstico e também dispensa o aviso', async () => {
    renderNotice(reporter());

    await userEvent.click(screen.getByRole('link', { name: 'Ver o que é enviado e desligar' }));

    expect(screen.getByTestId('where')).toHaveTextContent('/configuracoes/diagnostico');
    expect(window.localStorage.getItem('spock.errorReporting.notice')).toBe('seen');
  });

  it('sem destino no build, não há o que avisar', () => {
    renderNotice(reporter(false));

    expect(screen.queryByText('Relatórios de erro anônimos')).not.toBeInTheDocument();
  });

  it('quem já desligou não recebe o aviso de que o envio está ligado', () => {
    window.localStorage.setItem('spock.errorReporting', 'off');

    renderNotice(reporter());

    expect(screen.queryByText('Relatórios de erro anônimos')).not.toBeInTheDocument();
  });
});
