import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { useState } from 'react';
import { describe, expect, it } from 'vitest';

import type { UsageProfileId } from '../profiles';
import { ProfilePicker } from './profile-picker';

function Harness({ initial = [] }: { initial?: UsageProfileId[] }) {
  const [value, setValue] = useState<UsageProfileId[]>(initial);
  return (
    <AppProviders>
      <ProfilePicker value={value} onChange={setValue} />
      <output data-testid="valor">{value.join(',')}</output>
    </AppProviders>
  );
}

describe('ProfilePicker', () => {
  it('mostra os três perfis com nome e uma linha de descrição, sem a lista de recursos no cartão', async () => {
    render(<Harness />);

    const group = screen.getByRole('group', { name: 'Perfis de utilização' });
    expect(within(group).getAllByRole('checkbox')).toHaveLength(3);
    expect(screen.getByRole('checkbox', { name: 'Engenharia' })).toHaveAccessibleDescription(
      'Código, arquitetura e agentes que implementam e revisam junto com você.'
    );
    expect(screen.queryByText('Playwright')).not.toBeInTheDocument();
    await expectNoA11yViolations();
  });

  it('marca e desmarca vários pelo teclado, guardando na ordem canônica', async () => {
    const user = userEvent.setup();
    render(<Harness />);

    await user.tab();
    expect(screen.getByRole('checkbox', { name: 'Engenharia' })).toHaveFocus();
    await user.tab(); // "Ver o que inclui" de Engenharia
    await user.tab();
    expect(screen.getByRole('checkbox', { name: 'Qualidade' })).toHaveFocus();
    await user.keyboard(' ');
    await user.click(screen.getByRole('checkbox', { name: 'Engenharia' }));
    expect(screen.getByTestId('valor')).toHaveTextContent('engineering,quality');

    await user.click(screen.getByRole('checkbox', { name: 'Engenharia' }));
    expect(screen.getByTestId('valor')).toHaveTextContent(/^quality$/);
  });

  it('o detalhe do perfil abre sob demanda, diz que não é permissão e deixa escolher dali', async () => {
    const user = userEvent.setup();
    render(<Harness />);

    await user.click(screen.getByRole('button', { name: 'Ver o que inclui em Qualidade' }));
    const panel = await screen.findByRole('dialog', { name: 'Perfil Qualidade' });
    expect(within(panel).getByText('Playwright')).toBeInTheDocument();
    expect(within(panel).getByText(/Ele não concede permissões/)).toBeInTheDocument();
    expect(within(panel).getByText(/GitHub, Jira e um modelo de IA/)).toBeInTheDocument();

    await user.click(within(panel).getByRole('button', { name: 'Selecionar Qualidade' }));
    expect(screen.getByTestId('valor')).toHaveTextContent('quality');
    expect(within(panel).getByRole('button', { name: 'Remover Qualidade' })).toBeInTheDocument();
  });
});
