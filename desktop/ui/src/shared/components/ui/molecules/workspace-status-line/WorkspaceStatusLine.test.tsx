import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { expectNoA11yViolations } from '@/test/a11y';

import { WorkspaceStatusLine } from './WorkspaceStatusLine';

describe('WorkspaceStatusLine', () => {
  it('com a leitura concluída, diz a frase que a tela já sabe', () => {
    render(<WorkspaceStatusLine state="ready">9 componentes íntegros, 2 pedem atenção</WorkspaceStatusLine>);

    expect(screen.getByText('9 componentes íntegros, 2 pedem atenção')).toBeVisible();
  });

  it('enquanto carrega, só diz que está conferindo, sem afirmar o resultado', () => {
    render(<WorkspaceStatusLine state="loading">9 componentes íntegros</WorkspaceStatusLine>);

    expect(screen.getByText('Conferindo…')).toBeVisible();
    expect(screen.queryByText(/íntegros/)).not.toBeInTheDocument();
  });

  it('em falha, não afirma nada e admite que não conferiu', () => {
    render(<WorkspaceStatusLine state="error">9 componentes íntegros</WorkspaceStatusLine>);

    expect(screen.getByText('Não foi possível conferir agora.')).toBeVisible();
    expect(screen.queryByText(/íntegros/)).not.toBeInTheDocument();
  });

  it('aceita textos próprios para carregando e falha', () => {
    const { rerender } = render(<WorkspaceStatusLine state="loading" loadingText="Lendo o índice…" />);
    expect(screen.getByText('Lendo o índice…')).toBeVisible();

    rerender(<WorkspaceStatusLine state="error" errorText="O índice não respondeu." />);
    expect(screen.getByText('O índice não respondeu.')).toBeVisible();
  });

  it('anuncia a mudança de estado sem interromper a leitura', async () => {
    const { container } = render(<WorkspaceStatusLine state="ready">12 arquivos no índice</WorkspaceStatusLine>);

    expect(screen.getByText('12 arquivos no índice')).toHaveAttribute('aria-live', 'polite');
    await expectNoA11yViolations(container);
  });
});
