import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';

import { expectNoA11yViolations } from '@/test/a11y';

import { ProjectSelectionProvider, useProjectSelectionContext } from '../../context/project-selection-context';
import { NoProjectState } from '../../components/no-project-state';

function SwitcherProbe() {
  const { switcherOpen } = useProjectSelectionContext();
  return <p>{switcherOpen ? 'seletor aberto' : 'seletor fechado'}</p>;
}

const renderState = () =>
  render(
    <ProjectSelectionProvider picker={{ pick: () => Promise.resolve(null) }}>
      <NoProjectState />
      <SwitcherProbe />
    </ProjectSelectionProvider>
  );

describe('NoProjectState', () => {
  it('diz que falta um projeto e abre o seletor de projetos', async () => {
    renderState();

    expect(screen.getByText(/Nenhum projeto aberto/)).toBeInTheDocument();
    expect(screen.getByText('seletor fechado')).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Abrir um projeto' }));

    expect(screen.getByText('seletor aberto')).toBeInTheDocument();
  });

  it('não tem violações estruturais de acessibilidade', async () => {
    const { container } = renderState();
    await expectNoA11yViolations(container);
  });
});
