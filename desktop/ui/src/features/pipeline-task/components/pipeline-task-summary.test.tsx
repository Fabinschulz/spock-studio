import createFixture from '@contracts/fixtures/golden/pipeline-task-create.json';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';

import { pipelineTaskResultSchema } from '@/shared/schema/pipeline';

import { PipelineTaskSummary } from './pipeline-task-summary';

const { task, readiness } = pipelineTaskResultSchema.parse(createFixture);

describe('PipelineTaskSummary', () => {
  it('não aparece sem tarefa a acompanhar', () => {
    const { container } = render(
      <PipelineTaskSummary state={{ status: 'idle' }} refreshing={false} onRefresh={vi.fn()} />
    );

    expect(container).toBeEmptyDOMElement();
  });

  it('mostra o carregamento', () => {
    render(<PipelineTaskSummary state={{ status: 'loading' }} refreshing={false} onRefresh={vi.fn()} />);

    expect(screen.getByText('Lendo o ciclo da tarefa…')).toBeInTheDocument();
  });

  it('diz que a tarefa ainda não entrou no ciclo, sem tratar como erro', () => {
    render(<PipelineTaskSummary state={{ status: 'absent' }} refreshing={false} onRefresh={vi.fn()} />);

    expect(screen.getByText(/ainda não entrou no ciclo do Spock/)).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('mostra a falha e deixa tentar de novo', async () => {
    const onRefresh = vi.fn();
    render(
      <PipelineTaskSummary state={{ status: 'error', message: 'Falhou.' }} refreshing={false} onRefresh={onRefresh} />
    );

    expect(screen.getByText('Falhou.')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: /tentar de novo/i }));
    expect(onRefresh).toHaveBeenCalled();
  });

  it('lista os passos aplicáveis com o estado e quem alimentou, e o botão atualiza', async () => {
    const onRefresh = vi.fn();
    render(
      <PipelineTaskSummary
        state={{ status: 'ready', result: { task, readiness, items: [] } }}
        refreshing={false}
        onRefresh={onRefresh}
      />
    );

    const list = screen.getByRole('list', { name: 'Passos do ciclo' });
    const applicable = task.steps.filter((step) => step.applicability !== 'dismissed');
    expect(within(list).getAllByRole('listitem')).toHaveLength(applicable.length);
    expect(screen.getByRole('status')).toHaveTextContent(`0 de ${applicable.length} passos concluídos`);
    expect(screen.getAllByText('Sem registro').length).toBe(applicable.length);

    await userEvent.click(screen.getByRole('button', { name: 'Atualizar' }));
    expect(onRefresh).toHaveBeenCalledTimes(1);
  });

  it('diz, sem layout novo, que viabilidade e plano técnico não têm produtor no Spock', () => {
    render(
      <PipelineTaskSummary
        state={{ status: 'ready', result: { task, readiness, items: [] } }}
        refreshing={false}
        onRefresh={vi.fn()}
      />
    );

    const notes = screen.getAllByText(/^Sem produtor no Spock:/);
    expect(notes).toHaveLength(2);
    expect(notes[0]).toHaveTextContent(/viabilidade/);
    expect(notes[1]).toHaveTextContent(/plano técnico/);
  });

  it('enquanto atualiza, o botão fica desligado e o que estava na tela continua', () => {
    render(
      <PipelineTaskSummary
        state={{ status: 'ready', result: { task, readiness, items: [] } }}
        refreshing
        onRefresh={vi.fn()}
      />
    );

    expect(screen.getByRole('button', { name: 'Atualizando…' })).toBeDisabled();
    expect(screen.getByRole('list', { name: 'Passos do ciclo' })).toBeInTheDocument();
  });
});
