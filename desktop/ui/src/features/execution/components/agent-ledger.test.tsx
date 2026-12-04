import { render, screen, within } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { AgentLedger } from './agent-ledger';

describe('AgentLedger', () => {
  it('mostra a trilha viva com a etapa corrente em destaque', () => {
    render(
      <AgentLedger
        phase="working"
        outcome="Em andamento"
        stages={[
          { id: 'context', label: 'Contexto do projeto', glyph: 'done', detail: '1 trecho(s) recuperado(s)' },
          { id: 'agent-planning', label: 'Planejamento', glyph: 'running', detail: 'Agente, versão 1' }
        ]}
      />
    );

    expect(screen.getByText('O que o agente está fazendo')).toBeInTheDocument();
    const list = screen.getByRole('list', { name: 'Etapas (2)' });
    const [context, planning] = within(list).getAllByRole('listitem');
    expect(context).toHaveTextContent('Contexto do projeto');
    expect(planning).toHaveTextContent('Em andamento · Agente, versão 1');
    expect(within(planning!).getByRole('status')).toHaveTextContent('Agora');
  });

  it('no fim, fala no passado e mantém o ledger auditável', () => {
    render(
      <AgentLedger
        phase="done"
        outcome="Concluído"
        stages={[{ id: 'outcome', label: 'Resultado', glyph: 'done', detail: null }]}
      />
    );

    expect(screen.getByText('O que o agente fez')).toBeInTheDocument();
    expect(screen.getByRole('list', { name: 'Etapas (1)' })).toHaveTextContent('Encerrada');
  });
});
