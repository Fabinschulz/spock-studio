import { cleanup, render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it } from 'vitest';

import type { IntelligenceCarry, IntelligenceInspection } from '@/shared/schema';
import { expectNoA11yViolations } from '@/test/a11y';

import { IntelligenceSummary } from './intelligence-summary';

afterEach(cleanup);

const carried: IntelligenceCarry = {
  state: 'carried',
  items: [
    { path: 'spock.yaml', category: 'declaration', component: 'config', action: 'carry', reason: null },
    { path: '.mcp.json', category: 'integration', component: 'mcp', action: 'carry', reason: null },
    { path: 'CLAUDE.md', category: 'integration', component: 'rules', action: 'reused', reason: null },
    {
      path: '.claude/rules/x.md',
      category: 'harness',
      component: 'rules',
      action: 'modified',
      reason: 'editado depois do Spock'
    },
    { path: '.claude/settings.local.json', category: 'local', component: 'x', action: 'excluded', reason: null }
  ],
  counts: { created: 2, updated: 0, reused: 1, attention: 1 },
  commit: 'abcdef0123456789',
  localSetup: ['Instale o Spock Studio e abra o projeto nele.'],
  message: '2 arquivo(s) de inteligência levados para a branch da tarefa, num commit só deles.'
};

const inspection: IntelligenceInspection = {
  state: 'attention',
  engine: 'spock',
  specificationVersion: '4.0.0',
  assets: [{ category: 'integration', label: 'Integração com as IDEs e o MCP', total: 3, intact: 2, attention: 1 }],
  pending: ['Banco `erp`: defina as variáveis de ambiente de conexão.'],
  attention: ['.mcp.json: editado depois do Spock']
};

describe('Inteligência do projeto', () => {
  it('depois do preparo mostra os números, o commit à parte e esconde o que é local', async () => {
    const { container } = render(<IntelligenceSummary carry={carried} />);
    const section = within(screen.getByTestId('intelligence-summary'));

    expect(section.getByText('Levada para a branch')).toBeInTheDocument();
    expect(section.getByText('Criados: 2')).toBeInTheDocument();
    expect(section.getByText('Reaproveitados: 1')).toBeInTheDocument();
    expect(section.getByText('Precisam de atenção: 1')).toBeInTheDocument();
    expect(section.getByText(/commit à parte \(abcdef0123\)/)).toBeInTheDocument();
    expect(section.queryByText('.claude/settings.local.json')).not.toBeInTheDocument();
    await expectNoA11yViolations(container);
  });

  it('o detalhe abre sob demanda e marca o que o Spock não alterou', async () => {
    render(<IntelligenceSummary carry={carried} />);
    const user = userEvent.setup();

    await user.click(screen.getByText('Ver os arquivos'));

    expect(screen.getByText('.claude/rules/x.md')).toBeInTheDocument();
    expect(screen.getByText(/editado à mão no projeto, não levado/)).toBeInTheDocument();
  });

  it('num clone novo mostra o que o repositório trouxe, o que revisar e o que falta nesta máquina', () => {
    render(<IntelligenceSummary inspection={inspection} />);
    const section = within(screen.getByTestId('intelligence-summary'));

    expect(section.getByText('Precisa de atenção')).toBeInTheDocument();
    expect(section.getByText('Integração com as IDEs e o MCP: 2/3')).toBeInTheDocument();
    expect(section.getByText('.mcp.json: editado depois do Spock')).toBeInTheDocument();
    expect(section.getByText('Falta configurar nesta máquina')).toBeInTheDocument();
  });

  it('sem Harness do Spock não ocupa lugar na tela', () => {
    const { container } = render(
      <IntelligenceSummary
        carry={{ ...carried, state: 'not_applied' }}
        inspection={{ ...inspection, state: 'not_applied' }}
      />
    );

    expect(container).toBeEmptyDOMElement();
  });
});
