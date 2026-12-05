import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { useState } from 'react';
import { describe, expect, it } from 'vitest';

import { expectNoA11yViolations } from '@/test/a11y';

import { TabStrip, tabId, tabPanelId } from './TabStrip';

const TABS = [
  { id: 'query', label: 'Consulta' },
  { id: 'structure', label: 'Estrutura', badge: 5 },
  { id: 'diagram', label: 'Diagrama' }
] as const;

function Harness() {
  const [value, setValue] = useState<(typeof TABS)[number]['id']>('query');
  return (
    <>
      <TabStrip
        id="faixa"
        aria-label="Área de trabalho"
        tabs={TABS}
        value={value}
        onChange={setValue}
        trailing={<span>fim</span>}
      />
      <div role="tabpanel" id={tabPanelId('faixa', value)} aria-labelledby={tabId('faixa', value)}>
        Painel
      </div>
    </>
  );
}

describe('TabStrip', () => {
  it('anuncia a aba atual e só ela entra na ordem do Tab', () => {
    render(<Harness />);

    const tabs = screen.getAllByRole('tab');
    expect(tabs.map((tab) => tab.getAttribute('aria-selected'))).toEqual(['true', 'false', 'false']);
    expect(tabs.map((tab) => tab.tabIndex)).toEqual([0, -1, -1]);
    expect(screen.getByRole('tablist', { name: 'Área de trabalho' })).toBeVisible();
    expect(screen.getByRole('tab', { name: /Estrutura/ })).toHaveTextContent('5');
  });

  it('clicar troca a aba', async () => {
    render(<Harness />);

    await userEvent.click(screen.getByRole('tab', { name: 'Diagrama' }));

    expect(screen.getByRole('tab', { name: 'Diagrama' })).toHaveAttribute('aria-selected', 'true');
  });

  it('as setas trocam e levam o foco, dando a volta nas pontas; Home e End vão às pontas', async () => {
    render(<Harness />);
    screen.getByRole('tab', { name: 'Consulta' }).focus();

    await userEvent.keyboard('{ArrowLeft}');
    expect(screen.getByRole('tab', { name: 'Diagrama' })).toHaveFocus();
    expect(screen.getByRole('tab', { name: 'Diagrama' })).toHaveAttribute('aria-selected', 'true');

    await userEvent.keyboard('{ArrowRight}');
    expect(screen.getByRole('tab', { name: 'Consulta' })).toHaveFocus();

    await userEvent.keyboard('{End}');
    expect(screen.getByRole('tab', { name: 'Diagrama' })).toHaveFocus();
    await userEvent.keyboard('{Home}');
    expect(screen.getByRole('tab', { name: 'Consulta' })).toHaveFocus();
  });

  it('não tem violações de acessibilidade', async () => {
    const { container } = render(<Harness />);
    await expectNoA11yViolations(container);
  });
});
