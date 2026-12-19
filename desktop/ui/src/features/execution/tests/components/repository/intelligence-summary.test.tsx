import { cleanup, render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it } from 'vitest';

import type { ExecutionIntelligence, IntelligenceCarry, IntelligenceInspection } from '@/shared/schema';
import { expectNoA11yViolations } from '@/test/a11y';

import { IntelligenceSummary } from '../../../components/repository/intelligence-summary';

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
  counts: { created: 2, updated: 0, reused: 1, attention: 1, inPullRequest: 2 },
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
  attention: ['.mcp.json: editado depois do Spock'],
  recovered: 5,
  checks: [
    {
      id: 'integrity',
      label: 'Arquivos como o Spock os gravou',
      status: 'attention',
      detail: '1 arquivo(s) editado(s).',
      nextStep: 'Revise os arquivos listados.'
    },
    {
      id: 'command',
      label: 'Comando `spock` no PATH',
      status: 'pending',
      detail: 'O comando `spock` não está no PATH deste computador.',
      nextStep: 'Instale o Spock Studio.'
    },
    { id: 'safety', label: 'Sem segredo', status: 'ok', detail: 'Nenhum segredo.', nextStep: null }
  ],
  nextStep: 'Revise os arquivos de "O que revisar" antes de trabalhar.'
};

const born: ExecutionIntelligence = {
  items: [
    {
      path: '.spock/knowledge/pagamentos.md',
      category: 'knowledge',
      kind: 'knowledge',
      change: 'created',
      origin: 'agent',
      committed: true,
      reason: null
    },
    {
      path: '.claude/rules/estilo.md',
      category: 'harness',
      kind: 'rule',
      change: 'created',
      origin: 'person',
      committed: false,
      reason: null
    },
    {
      path: '.spock/decisions/acesso.md',
      category: 'knowledge',
      kind: 'decision',
      change: 'created',
      origin: 'agent',
      committed: false,
      reason: 'parece conter um segredo'
    }
  ],
  counts: { created: 3, modified: 0, removed: 0, attention: 1, inPullRequest: 1, uncommitted: 2 },
  truncated: false
};

describe('Inteligência do projeto', () => {
  it('depois do preparo mostra os números, o commit à parte e esconde o que é local', async () => {
    const { container } = render(<IntelligenceSummary carry={carried} />);
    const section = within(screen.getByTestId('intelligence-summary'));

    expect(section.getByText('Levada para a branch')).toBeInTheDocument();
    expect(section.getByText('Criados: 2')).toBeInTheDocument();
    expect(section.getByText('Já estavam na base: 1')).toBeInTheDocument();
    expect(section.getByText('Precisam de atenção: 1')).toBeInTheDocument();
    expect(section.getByText('Incorporados ao PR: 2')).toBeInTheDocument();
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

  it('num clone novo mostra o recuperado, as validações feitas e pendentes e o próximo passo', async () => {
    const { container } = render(<IntelligenceSummary inspection={inspection} fromRepository />);
    const section = within(screen.getByTestId('intelligence-summary'));

    expect(section.getByText('Precisa de atenção')).toBeInTheDocument();
    expect(section.getByText('Recuperados do repositório: 5')).toBeInTheDocument();
    expect(section.getByText('Integração com as IDEs e o MCP: 2/3')).toBeInTheDocument();
    expect(section.getByText('Validações feitas: 1')).toBeInTheDocument();
    expect(section.getByText('Validações pendentes: 2')).toBeInTheDocument();
    expect(section.getByText('.mcp.json: editado depois do Spock')).toBeInTheDocument();
    expect(section.getByText('Falta configurar nesta máquina')).toBeInTheDocument();
    expect(section.getByText(/Revise os arquivos de "O que revisar" antes de trabalhar/)).toBeInTheDocument();
    await expectNoA11yViolations(container);
  });

  it('o que foi aplicado na pasta de quem configurou não se diz "recuperado do repositório"', () => {
    render(<IntelligenceSummary inspection={{ ...inspection, state: 'ready', attention: [] }} />);
    const section = within(screen.getByTestId('intelligence-summary'));

    expect(section.queryByText(/Recuperados do repositório/)).not.toBeInTheDocument();
    expect(section.getByText('Aplicada no projeto')).toBeInTheDocument();
  });

  it('as conferências abrem em lista, com o resultado e o próximo passo de cada uma', async () => {
    render(<IntelligenceSummary inspection={inspection} />);
    const user = userEvent.setup();

    await user.click(screen.getByText('O que o Spock conferiu'));

    expect(
      screen.getByText(/Comando `spock` no PATH \(pendente\): O comando `spock` não está no PATH/)
    ).toBeInTheDocument();
    expect(screen.getByText(/Sem segredo \(em ordem\)/)).toBeInTheDocument();
  });

  it('a inteligência criada na tarefa mostra a origem, o que ainda não foi commitado e o que não pode ser commitado', async () => {
    render(<IntelligenceSummary carry={carried} execution={born} />);
    const section = within(screen.getByTestId('intelligence-summary'));
    const user = userEvent.setup();

    expect(section.getByText('Criados na tarefa: 3')).toBeInTheDocument();
    expect(section.getByText('Incorporados ao PR: 3')).toBeInTheDocument();
    await user.click(section.getByText('O que nasceu durante a tarefa'));

    expect(section.getByText(/conhecimento criado pelo agente/)).toBeInTheDocument();
    expect(section.getByText(/regra criado por uma pessoa, ainda sem commit/)).toBeInTheDocument();
    expect(section.getByText(/não commite sem revisar: parece conter um segredo/)).toBeInTheDocument();
    expect(section.getByText(/2 arquivo\(s\) só existem na pasta da tarefa/)).toBeInTheDocument();
  });

  it('sem Harness, a inteligência criada na tarefa ainda aparece', () => {
    render(<IntelligenceSummary execution={born} />);

    expect(screen.getByText('Criados na tarefa: 3')).toBeInTheDocument();
  });

  it('cada indicador tem uma dica de verdade, alcançável por teclado', async () => {
    render(<IntelligenceSummary carry={carried} inspection={inspection} fromRepository />);
    const user = userEvent.setup();

    await user.tab();

    // Só os números que mudam uma decisão ficam à vista; o resto da contagem está em "Detalhes da inteligência".
    expect(screen.getByRole('button', { name: /Precisam de atenção: 1/ })).toHaveFocus();
    expect(await screen.findByRole('tooltip')).toHaveTextContent(/o Spock não os alterou/);
  });

  it('a dica do PR diz que o que não foi commitado não conta', async () => {
    render(<IntelligenceSummary carry={carried} />);
    const user = userEvent.setup();

    await user.hover(screen.getByRole('button', { name: 'Incorporados ao PR: 2' }));

    expect(await screen.findByRole('tooltip')).toHaveTextContent(/O que ainda não foi commitado não conta/);
  });

  it('sem Harness do Spock nem inteligência criada, não ocupa lugar na tela', () => {
    const { container } = render(
      <IntelligenceSummary
        carry={{ ...carried, state: 'not_applied' }}
        inspection={{ ...inspection, state: 'not_applied' }}
        execution={{ ...born, items: [] }}
      />
    );

    expect(container).toBeEmptyDOMElement();
  });
});
