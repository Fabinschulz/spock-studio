import { fireEvent, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { Button } from '@mariliz/ui-kit';
import { useState } from 'react';
import { describe, expect, it, vi } from 'vitest';

import { AppProviders } from '../../../providers';
import { ConfirmGate } from './ConfirmGate';

function renderGate() {
  const onConfirm = vi.fn();
  render(
    <AppProviders>
      <ConfirmGate
        label="Desvincular a conexão"
        confirmLabel="Desvincular"
        message="O projeto deixa de ler desta conexão."
        onConfirm={onConfirm}
      >
        {(ask) => (
          <Button type="button" onClick={ask}>
            Desvincular conexão
          </Button>
        )}
      </ConfirmGate>
    </AppProviders>
  );
  return { onConfirm };
}

/** Uma linha com mais de um botão antes do que abre a confirmação, e a ação que os desliga enquanto roda. */
function RowWithGate({ busyAfterConfirm = false }: { busyAfterConfirm?: boolean }) {
  const [busy, setBusy] = useState(false);
  return (
    <AppProviders>
      <Button type="button">Antes da linha</Button>
      <ConfirmGate
        label="Remover a conexão"
        confirmLabel="Remover conexão"
        message="Só o registro sai."
        onConfirm={() => setBusy(busyAfterConfirm)}
      >
        {(ask) => (
          <div>
            <Button type="button" disabled={busy}>
              Validar
            </Button>
            <Button type="button" disabled={busy} onClick={ask}>
              Remover
            </Button>
          </div>
        )}
      </ConfirmGate>
      <Button type="button">Depois da linha</Button>
    </AppProviders>
  );
}

describe('ConfirmGate', () => {
  it('o botão abre a confirmação no lugar dele e desistir volta sem agir', async () => {
    const { onConfirm } = renderGate();

    await userEvent.click(screen.getByRole('button', { name: 'Desvincular conexão' }));
    expect(screen.getByRole('group', { name: 'Desvincular a conexão' })).toHaveTextContent('deixa de ler');
    expect(screen.queryByRole('button', { name: 'Desvincular conexão' })).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Manter' }));
    expect(screen.getByRole('button', { name: 'Desvincular conexão' })).toBeInTheDocument();
    expect(onConfirm).not.toHaveBeenCalled();
  });

  it('confirmar fecha a confirmação e então age', async () => {
    const { onConfirm } = renderGate();

    await userEvent.click(screen.getByRole('button', { name: 'Desvincular conexão' }));
    await userEvent.click(screen.getByRole('button', { name: 'Desvincular' }));

    expect(onConfirm).toHaveBeenCalledOnce();
    expect(screen.queryByRole('group', { name: 'Desvincular a conexão' })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Desvincular conexão' })).toBeInTheDocument();
  });

  it('Esc devolve o foco ao botão que abriu a confirmação', async () => {
    renderGate();

    await userEvent.click(screen.getByRole('button', { name: 'Desvincular conexão' }));
    expect(screen.getByRole('button', { name: 'Manter' })).toHaveFocus();
    await userEvent.keyboard('{Escape}');

    expect(screen.getByRole('button', { name: 'Desvincular conexão' })).toHaveFocus();
  });

  it('desistir pelo botão devolve o foco ao botão que abriu a confirmação', async () => {
    renderGate();

    await userEvent.click(screen.getByRole('button', { name: 'Desvincular conexão' }));
    await userEvent.click(screen.getByRole('button', { name: 'Manter' }));

    expect(screen.getByRole('button', { name: 'Desvincular conexão' })).toHaveFocus();
  });

  it('confirmar devolve o foco ao botão que abriu, se ele volta habilitado', async () => {
    renderGate();

    await userEvent.click(screen.getByRole('button', { name: 'Desvincular conexão' }));
    await userEvent.click(screen.getByRole('button', { name: 'Desvincular' }));

    expect(screen.getByRole('button', { name: 'Desvincular conexão' })).toHaveFocus();
  });

  it('com vários botões, o foco volta ao que abriu, e não ao primeiro', async () => {
    render(<RowWithGate />);

    await userEvent.click(screen.getByRole('button', { name: 'Remover' }));
    await userEvent.keyboard('{Escape}');

    expect(screen.getByRole('button', { name: 'Remover' })).toHaveFocus();
  });

  it('sem saber quem abriu, o foco vai ao primeiro botão habilitado dos que voltaram', async () => {
    render(<RowWithGate />);

    // O clique sem foco é o do WebKit no macOS, onde clicar num botão não o foca.
    fireEvent.click(screen.getByRole('button', { name: 'Remover' }));
    await userEvent.keyboard('{Escape}');

    expect(screen.getByRole('button', { name: 'Validar' })).toHaveFocus();
  });

  it('se a ação desliga os botões que voltam, o foco não é levado a nenhum outro', async () => {
    render(<RowWithGate busyAfterConfirm />);

    await userEvent.click(screen.getByRole('button', { name: 'Remover' }));
    await userEvent.click(screen.getByRole('button', { name: 'Remover conexão' }));

    expect(screen.getByRole('button', { name: 'Remover' })).toBeDisabled();
    expect(document.body).toHaveFocus();
  });
});
