import { render, screen, within } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { AgentLedger } from '../../../components/activity/agent-ledger';

describe('AgentLedger', () => {
  it('mostra a trilha viva com a etapa corrente em destaque', () => {
    render(
      <AgentLedger
        phase="working"
        outcome="Em andamento"
        stages={[
          {
            id: 'context',
            label: 'Contexto do projeto',
            actor: 'spock',
            glyph: 'done',
            detail: '1 trecho(s) recuperado(s)'
          },
          { id: 'agent-planning', label: 'Planejamento', actor: 'spock', glyph: 'running', detail: 'Versão 1' },
          { id: 'evaluation', label: 'Avaliação', actor: 'check', glyph: 'pending', detail: null }
        ]}
      />
    );

    expect(screen.getByText('O que o Spock está fazendo')).toBeInTheDocument();
    const list = screen.getByRole('list', { name: 'Etapas (3)' });
    const [context, planning, evaluation] = within(list).getAllByRole('listitem');
    expect(context).toHaveTextContent('Contexto do projeto');
    expect(planning).toHaveTextContent('Em andamento · Versão 1');
    expect(planning).not.toHaveTextContent(/agente/i);
    expect(within(planning!).getByRole('status')).toHaveTextContent('Agora');
    // Cada etapa diz quem a conduz: o Spock lê e planeja, e a avaliação é uma verificação.
    expect(within(context!).getByText('Spock')).toBeInTheDocument();
    expect(within(planning!).getByText('Spock')).toBeInTheDocument();
    expect(within(evaluation!).getByText('Verificação')).toBeInTheDocument();
  });

  it('no fim, fala no passado e mantém o ledger auditável', () => {
    render(
      <AgentLedger
        phase="done"
        outcome="Concluído"
        stages={[{ id: 'outcome', label: 'Resultado', actor: 'spock', glyph: 'done', detail: null }]}
      />
    );

    expect(screen.getByText('O que o Spock fez')).toBeInTheDocument();
    expect(screen.getByRole('list', { name: 'Etapas (1)' })).toHaveTextContent('Encerrada');
  });
});
