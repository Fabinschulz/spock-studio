import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { AppProviders } from '@/shared/components';
import type { OpenWorkItem } from '@/shared/schema';
import { expectNoA11yViolations } from '@/test/a11y';

import type { BootApi } from '../service/boot-api';
import { OpenItemsPicker } from './open-items-picker';

const daysAgo = (days: number) => new Date(Date.now() - days * 86_400_000).toISOString();

const item = (over: Partial<OpenWorkItem>): OpenWorkItem => ({
  source: 'jira',
  key: 'APP-1',
  title: 'Algo',
  type: 'Task',
  status: 'A fazer',
  statusCategory: 'todo',
  priority: null,
  url: 'https://example.test/APP-1',
  updatedAt: daysAgo(2),
  assignees: ['ana'],
  ...over
});

const ITEMS: OpenWorkItem[] = [
  item({ key: 'APP-1', title: 'Corrigir arredondamento', type: 'Bug', priority: 'High', assignees: [] }),
  item({
    key: 'APP-2',
    title: 'Cobrar frete por região',
    type: 'Story',
    statusCategory: 'inProgress',
    status: 'Em andamento'
  }),
  item({ key: 'APP-3', title: 'Atualizar dependências', type: 'Task', updatedAt: daysAgo(60) }),
  item({ key: 'APP-4', title: 'Tela de login quebra', type: 'Bug', priority: 'Low' })
];

function renderPicker(items: OpenWorkItem[] = ITEMS) {
  const api = {
    openItems: vi.fn().mockResolvedValue({
      projectId: 'p-1',
      generatedAt: new Date().toISOString(),
      complete: true,
      total: items.length,
      items,
      limitations: []
    })
  } as unknown as BootApi;
  const onPick = vi.fn();
  const onRemoved = vi.fn();
  const view = render(
    <AppProviders>
      <OpenItemsPicker api={api} projectId="p-1" onPick={onPick} onRemoved={onRemoved} />
    </AppProviders>
  );
  return { ...view, onPick, onRemoved };
}

const summary = () => screen.findByRole('list', { name: 'Resumo das tarefas abertas' });
const rowKeys = () =>
  screen
    .getAllByRole('button', { name: /^Atuar na tarefa/ })
    .map((button) => /APP-\d/.exec(button.getAttribute('aria-label') ?? '')?.[0]);

describe('OpenItemsPicker · tipo e métricas das tarefas', () => {
  beforeEach(() => {
    window.localStorage.clear();
  });

  it('resume por tipo e por sinal de atenção, só com o que a lista tem', async () => {
    renderPicker();
    const metrics = within(await summary());

    expect(metrics.getByRole('button', { name: /^Bugs: 2/ })).toBeInTheDocument();
    expect(metrics.getByRole('button', { name: /^Funcionalidades: 1/ })).toBeInTheDocument();
    expect(metrics.getByRole('button', { name: /^Tarefas: 1/ })).toBeInTheDocument();
    expect(metrics.getByRole('button', { name: /^Prioridade alta: 1/ })).toBeInTheDocument();
    expect(metrics.getByRole('button', { name: /^Sem responsável: 1/ })).toBeInTheDocument();
    expect(metrics.getByRole('button', { name: /^Paradas: 1/ })).toBeInTheDocument();
    expect(metrics.queryByText('Épicos')).not.toBeInTheDocument();
  });

  it('sem tarefa parada ou sem responsável, esses números não aparecem', async () => {
    renderPicker([item({ key: 'APP-9', type: 'Bug' })]);
    const metrics = within(await summary());

    expect(metrics.getByRole('button', { name: /^Bugs: 1/ })).toBeInTheDocument();
    expect(metrics.queryByRole('button', { name: /^Paradas/ })).not.toBeInTheDocument();
    expect(metrics.queryByRole('button', { name: /^Sem responsável/ })).not.toBeInTheDocument();
  });

  it('dentro de cada situação, a prioridade mais alta vem primeiro e o bug antes do resto', async () => {
    renderPicker();
    await summary();

    // A fazer: APP-1 (Bug, alta), APP-4 (Bug, baixa), APP-3 (Task, sem prioridade); em andamento: APP-2.
    expect(rowKeys()).toEqual(['APP-2', 'APP-1', 'APP-4', 'APP-3']);
  });

  it('clicar em Bugs mostra só os bugs, e clicar de novo mostra tudo', async () => {
    renderPicker();
    const metrics = within(await summary());

    await userEvent.click(metrics.getByRole('button', { name: /^Bugs: 2/ }));
    expect(metrics.getByRole('button', { name: /^Bugs: 2/ })).toHaveAttribute('aria-pressed', 'true');
    expect(rowKeys()).toEqual(['APP-1', 'APP-4']);

    await userEvent.click(metrics.getByRole('button', { name: /^Bugs: 2/ }));
    expect(rowKeys()).toHaveLength(4);
  });

  it('o recorte por sinal de atenção filtra a lista', async () => {
    renderPicker();
    const metrics = within(await summary());

    await userEvent.click(metrics.getByRole('button', { name: /^Paradas: 1/ }));
    expect(rowKeys()).toEqual(['APP-3']);

    await userEvent.click(metrics.getByRole('button', { name: /^Sem responsável: 1/ }));
    expect(rowKeys()).toEqual(['APP-1']);
  });

  it('a linha mostra o tipo, a prioridade e a idade, e o leitor de tela as recebe como descrição', async () => {
    renderPicker();
    await summary();

    const row = screen.getByRole('button', { name: 'Atuar na tarefa APP-1: Corrigir arredondamento' });
    expect(row).toHaveTextContent('Bug');
    expect(row).toHaveTextContent('Prioridade High');
    expect(row).toHaveTextContent('atualizada há 2 dias');
    expect(row).toHaveAccessibleDescription(/Bug.*Prioridade High/);
  });

  it('os detalhes trazem tipo, prioridade e a data com a idade', async () => {
    renderPicker();
    await summary();

    await userEvent.click(screen.getByRole('button', { name: 'Ver detalhes de APP-3' }));

    const details = screen.getByText('Tipo').closest('dl') as HTMLElement;
    expect(within(details).getByText('Sem prioridade')).toBeInTheDocument();
    expect(within(details).getByText(/sem mudança há 30 dias ou mais/)).toBeInTheDocument();
  });

  it('tirar da lista a última tarefa de um recorte desliga o recorte e atualiza os números', async () => {
    renderPicker();
    const metrics = within(await summary());

    await userEvent.click(metrics.getByRole('button', { name: /^Paradas: 1/ }));
    await userEvent.click(screen.getByRole('button', { name: 'Remover da lista: APP-3: Atualizar dependências' }));

    await waitFor(() => expect(rowKeys()).toHaveLength(3));
    expect(within(await summary()).queryByRole('button', { name: /^Paradas/ })).not.toBeInTheDocument();
  });

  it('não tem violações de acessibilidade', async () => {
    const { container } = renderPicker();
    await summary();
    await expectNoA11yViolations(container);
  });
});
