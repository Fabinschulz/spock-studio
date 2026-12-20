import notAssessedFixture from '@contracts/fixtures/golden/task-readiness-not-assessed.json';
import viewFixture from '@contracts/fixtures/golden/task-readiness-view.json';
import { cleanup, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it } from 'vitest';

import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { taskReadinessViewSchema, type TaskReadinessView } from '@/shared/schema';
import { expectNoA11yViolations } from '@/test/a11y';

import { TaskReadinessPanel } from '../../components/task-readiness-panel';

afterEach(cleanup);

const golden = (fixture: unknown): TaskReadinessView => taskReadinessViewSchema.parse(fixture);

type Handler = (params: Record<string, unknown>) => unknown;

function fakeEngine(handlers: Record<string, Handler>) {
  const calls: { method: string; params: Record<string, unknown> }[] = [];
  const client: EngineClient = {
    async request(method, params, schema) {
      calls.push({ method, params });
      const handler = handlers[method];
      if (!handler) throw new Error(`Método sem resposta no dublê: ${method}`);
      return schema.parse(handler(params));
    },
    async onEvent() {
      return () => {};
    }
  };
  return { client, calls };
}

function show(client: EngineClient) {
  return render(
    <AppProviders>
      <TaskReadinessPanel client={client} projectId="p-000000000001" taskKey="APP-7" />
    </AppProviders>
  );
}

const blocked = () => ({ 'task.readiness.get': () => viewFixture });

describe('TaskReadinessPanel', () => {
  it('mostra a tarefa impedida com cada pergunta, o porquê, quem costuma responder e o que bloqueia', async () => {
    const { client } = fakeEngine(blocked());
    show(client);

    expect(await screen.findByText('Impedida')).toBeInTheDocument();
    const questions = screen.getByRole('list', { name: 'Perguntas em aberto' });
    const items = within(questions).getAllByRole('listitem', { name: /^Pergunta \d+$/ });
    expect(items).toHaveLength(2);
    for (const item of items) {
      expect(within(item).getByText('Por que importa')).toBeInTheDocument();
      expect(within(item).getByText('Quem costuma responder')).toBeInTheDocument();
      expect(within(item).getByText('Bloqueia')).toBeInTheDocument();
    }
    expect(screen.getByText(/faltam 2 informações obrigatórias/)).toBeInTheDocument();
  });

  it('a resposta que não contou aparece como tal, com o motivo, para ninguém achar que resolveu', async () => {
    const { client } = fakeEngine(blocked());
    show(client);

    await screen.findByText('Impedida');

    expect(screen.getAllByText('Resposta que não contou').length).toBeGreaterThan(0);
  });

  it('copia o contexto da tarefa impedida, anuncia "Copiado" e o texto colado é o curto e educado', async () => {
    const user = userEvent.setup();
    const { client } = fakeEngine(blocked());
    show(client);

    await user.click(await screen.findByRole('button', { name: 'Copiar contexto da tarefa impedida' }));

    const copied = await navigator.clipboard.readText();
    expect(copied).toContain('Situação: impedida.');
    expect(copied).toContain('Por que importa:');
    expect(copied.trimEnd().endsWith('Obrigado!')).toBe(true);
    expect(await screen.findByRole('button', { name: 'Copiado' })).toBeInTheDocument();
    expect(screen.getByText('Contexto da tarefa copiado. Cole onde quiser pedir a informação.')).toBeInTheDocument();
    expect(
      screen.getAllByRole('status').some((node) => /Contexto da tarefa copiado/.test(node.textContent ?? ''))
    ).toBe(true);
  });

  it('copia uma pergunta só, com nome acessível que diz qual', async () => {
    const user = userEvent.setup();
    const { client } = fakeEngine(blocked());
    show(client);

    await user.click(await screen.findByRole('button', { name: 'Copiar pergunta 2' }));

    const copied = await navigator.clipboard.readText();
    expect(copied).toContain('Pergunta:');
    expect(copied).not.toContain('Situação: impedida.');
  });

  it('registra a resposta com a origem escolhida e mostra o aviso do motor sem recarregar', async () => {
    const user = userEvent.setup();
    const after = { ...golden(viewFixture), blockingOpen: 1 };
    const { client, calls } = fakeEngine({
      ...blocked(),
      'task.readiness.answer': () => after
    });
    show(client);

    const first = (await screen.findAllByRole('listitem', { name: /^Pergunta 1$/ }))[0]!;
    await user.type(
      within(first).getByRole('textbox', { name: /^Resposta/ }),
      'O endereço segue POST /api/pedidos com os mesmos campos.'
    );
    await user.type(within(first).getByRole('textbox', { name: /Quem respondeu/ }), 'Ana do negócio');
    await user.click(within(first).getByRole('button', { name: 'Registrar resposta' }));

    await waitFor(() => expect(calls.some((call) => call.method === 'task.readiness.answer')).toBe(true));
    const call = calls.find((item) => item.method === 'task.readiness.answer')!;
    expect(call.params).toMatchObject({
      projectId: 'p-000000000001',
      taskKey: 'APP-7',
      text: 'O endereço segue POST /api/pedidos com os mesmos campos.',
      source: 'analyst',
      who: 'Ana do negócio'
    });
    expect(
      (await screen.findAllByText(/Resposta registrada|não conta|ainda falta|Ficou faltando/i)).length
    ).toBeGreaterThan(0);
  });

  it('pergunta obrigatória não tem o botão de dispensar e a tela diz por quê', async () => {
    const { client } = fakeEngine(blocked());
    show(client);

    const first = (await screen.findAllByRole('listitem', { name: /^Pergunta 1$/ }))[0]!;

    expect(within(first).getByText('Bloqueia')).toBeInTheDocument();
    expect(within(first).getByText(/Pergunta obrigatória: não pode ser dispensada/)).toBeInTheDocument();
    expect(within(first).queryByRole('button', { name: 'Dispensar a pergunta' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Dispensar a pergunta' })).not.toBeInTheDocument();
  });

  it('a opcional dispensada aparece entre as já tratadas, com o motivo escrito e quem registrou', async () => {
    const user = userEvent.setup();
    const { client } = fakeEngine(blocked());
    show(client);

    await user.click(await screen.findByText(/Perguntas já tratadas/));
    const treated = screen.getByRole('list', { name: 'Perguntas já tratadas' });

    expect(within(treated).getByText('Dispensada', { selector: 'strong' })).toBeInTheDocument();
    expect(within(treated).getByText(/O escopo foi fechado com o time de negócio/)).toBeInTheDocument();
  });

  it('dispensar uma opcional exige o motivo escrito: com motivo curto o botão fica desabilitado', async () => {
    const user = userEvent.setup();
    const base = golden(viewFixture);
    const withOpenOptional: TaskReadinessView = {
      ...base,
      round: {
        ...base.round!,
        questions: base.round!.questions.map((question) =>
          question.status === 'dismissed' ? { ...question, status: 'open' as const, answers: [] } : question
        )
      }
    };
    const { client, calls } = fakeEngine({
      'task.readiness.get': () => withOpenOptional,
      'task.readiness.dismiss': () => viewFixture
    });
    show(client);

    const optional = (await screen.findAllByRole('listitem', { name: /^Pergunta \d+$/ })).find((item) =>
      within(item).queryByText('Opcional')
    )!;
    await user.click(within(optional).getByRole('button', { name: 'Dispensar a pergunta' }));
    const submit = within(optional).getByRole('button', { name: 'Dispensar com este motivo' });
    expect(submit).toBeDisabled();

    await user.type(within(optional).getByRole('textbox', { name: /Motivo para dispensar/ }), 'Não vale a pena');
    expect(submit).toBeDisabled();
    await user.type(
      within(optional).getByRole('textbox', { name: /Motivo para dispensar/ }),
      ' perguntar isso agora porque o time confirmou.'
    );
    expect(submit).toBeEnabled();
    await user.click(submit);

    await waitFor(() => expect(calls.some((call) => call.method === 'task.readiness.dismiss')).toBe(true));
    expect(calls.find((call) => call.method === 'task.readiness.dismiss')!.params).toMatchObject({
      projectId: 'p-000000000001',
      taskKey: 'APP-7'
    });
  });

  it('sem modelo configurado o pedido ao modelo fica desabilitado e a tela diz por quê, sem fingir', async () => {
    const { client } = fakeEngine(blocked());
    show(client);

    const button = await screen.findByRole('button', { name: 'Pedir mais perguntas ao modelo' });

    expect(button).toBeDisabled();
    expect(screen.getByText(/Perguntas por modelo indisponíveis: nenhum modelo configurado/)).toBeInTheDocument();
  });

  it('tarefa nunca avaliada convida a avaliar e não mostra pergunta nem botão de copiar', async () => {
    const user = userEvent.setup();
    const { client, calls } = fakeEngine({
      'task.readiness.get': () => notAssessedFixture,
      'task.readiness.evaluate': () => viewFixture
    });
    show(client);

    expect(await screen.findByText('Ainda não avaliada')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Copiar contexto da tarefa impedida' })).not.toBeInTheDocument();
    expect(screen.queryByRole('list', { name: 'Perguntas em aberto' })).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Avaliar a tarefa' }));

    expect(await screen.findByText('Impedida')).toBeInTheDocument();
    expect(calls.find((call) => call.method === 'task.readiness.evaluate')!.params).toMatchObject({ withModel: false });
  });

  it('mostra o histórico e como o Spock decidiu, com "Sem dado" onde o mapa não mediu', async () => {
    const user = userEvent.setup();
    const { client } = fakeEngine(blocked());
    show(client);

    await user.click(await screen.findByText('Como o Spock decidiu'));

    expect(screen.getByText(/Arquivos que dependem do que a tarefa toca: Sem dado/)).toBeInTheDocument();
    expect(screen.getByText(/Nenhum modelo decidiu o estado/)).toBeInTheDocument();
    expect(screen.getByText(/Histórico \(\d+ rodadas?\)/)).toBeInTheDocument();
  });

  it('diz quando a leitura falhou e permite tentar de novo', async () => {
    const { client } = fakeEngine({
      'task.readiness.get': () => {
        throw new Error('motor fora do ar');
      }
    });
    show(client);

    expect(await screen.findByRole('button', { name: /Tentar de novo/ })).toBeInTheDocument();
  });

  it('não tem violação de acessibilidade com a tarefa impedida na tela', async () => {
    const { client } = fakeEngine(blocked());
    const { container } = show(client);
    await screen.findByText('Impedida');

    await expectNoA11yViolations(container);
  });
});
