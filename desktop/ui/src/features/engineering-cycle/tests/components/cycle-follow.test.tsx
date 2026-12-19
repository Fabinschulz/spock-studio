import { cleanup, render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { afterEach, describe, expect, it, vi } from 'vitest';

import { expectNoA11yViolations } from '@/test/a11y';
import { baseTask, fakeCycleEngine } from '@/test/cycle-engine';

import { followCycle } from '../../domain/followed-cycle';
import { CycleFollow } from '../../components/cycle-follow';

afterEach(cleanup);

function show(keys: string[], blocked: Record<string, string> = {}) {
  const engine = fakeCycleEngine();
  const onShow = vi.fn();
  const onClose = vi.fn();
  const view = render(
    <MemoryRouter>
      <CycleFollow
        client={engine.client}
        projectId="p-000000000001"
        followed={followCycle(keys.map((key) => ({ key, blockedBy: blocked[key] ?? null })))!}
        onShow={onShow}
        onClose={onClose}
      />
    </MemoryRouter>
  );
  return { ...view, engine, onShow, onClose };
}

describe('CycleFollow', () => {
  it('mostra o ciclo da tarefa aberta com as mesmas etapas da tela cheia', async () => {
    const { engine, container } = show([baseTask.key]);

    expect(screen.getByRole('heading', { name: `Ciclo de ${baseTask.key}` })).toBeInTheDocument();
    await screen.findByRole('list', { name: 'Detalhe de cada etapa' });
    expect(engine.calls[0]).toMatchObject({ method: 'pipeline.task.sync', params: { key: baseTask.key } });
    expect(screen.getByRole('link', { name: 'Tela cheia' })).toHaveAttribute('href', `/ciclo/${baseTask.key}`);
    expect(screen.queryByRole('group', { name: /Tarefas do plano/ })).not.toBeInTheDocument();
    await expectNoA11yViolations(container);
  });

  it('na Home o painel de execução vem primeiro e o detalhe das etapas fica recolhido', async () => {
    const { container } = show([baseTask.key]);

    expect(await screen.findByRole('region', { name: 'Execução da tarefa' })).toBeInTheDocument();
    const details = screen.getByText('Detalhes de cada etapa').closest('details')!;
    expect(details).not.toHaveAttribute('open');
    expect(screen.queryByRole('region', { name: 'Resumo do ciclo' })).not.toBeInTheDocument();
    await expectNoA11yViolations(container);
  });

  it('com várias tarefas, troca de uma para outra e pode ser fechado', async () => {
    const user = userEvent.setup();
    const { onShow, onClose } = show([baseTask.key, 'ABC-99']);
    await screen.findByRole('list', { name: 'Detalhe de cada etapa' });

    const tasks = within(screen.getByRole('group', { name: /Tarefas do plano/ }));
    expect(tasks.getByRole('button', { name: baseTask.key })).toHaveAttribute('aria-pressed', 'true');
    await user.click(tasks.getByRole('button', { name: 'ABC-99' }));
    expect(onShow).toHaveBeenCalledWith('ABC-99');

    await user.click(screen.getByRole('button', { name: 'Fechar' }));
    expect(onClose).toHaveBeenCalled();
  });

  it('avisa quando o plano aprovado deixou a tarefa bloqueada, com o motivo do plano', async () => {
    show([baseTask.key], { [baseTask.key]: 'Sem critérios de aceite mínimos.' });
    await screen.findByRole('list', { name: 'Detalhe de cada etapa' });

    expect(screen.getByText('Bloqueada no plano aprovado')).toBeInTheDocument();
    expect(screen.getByText(/Sem critérios de aceite mínimos\. Ela só entra no cronograma/)).toBeInTheDocument();
  });

  it('tarefa livre no plano não leva aviso de bloqueio', async () => {
    show([baseTask.key]);
    await screen.findByRole('list', { name: 'Detalhe de cada etapa' });
    expect(screen.queryByText('Bloqueada no plano aprovado')).not.toBeInTheDocument();
  });
});
