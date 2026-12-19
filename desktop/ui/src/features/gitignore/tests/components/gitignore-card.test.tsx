import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';

import { EngineError, type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { GitIgnoreCard } from '../../components/gitignore-card';

const projectId = 'p-000000000001';

const diff = '--- a/.gitignore\n+++ b/.gitignore\n@@ -1 +1,3 @@\n node_modules/\n+bin/\n+obj/\n';

const base = {
  planId: '',
  path: '.gitignore',
  state: 'ok',
  message: 'O .gitignore já cobre o que o Spock reconhece.',
  stacks: [{ id: 'node', label: 'Node', directories: ['frontend'] }],
  added: [] as string[],
  change: null as object | null,
  tracked: [] as object[],
  trackedRead: true,
  removeCommand: null as string | null
};

const change = (op: 'create' | 'update') => ({
  path: '.gitignore',
  op,
  diff,
  truncated: false,
  beforeHash: op === 'create' ? null : 'aaa',
  afterHash: 'bbb'
});

const complement = {
  ...base,
  planId: 'gi-123',
  state: 'complement',
  message: 'Faltam regras para as stacks vistas.',
  stacks: [
    { id: 'node', label: 'Node', directories: ['frontend'] },
    { id: 'dotnet', label: '.NET', directories: ['backend'] }
  ],
  added: ['bin/', 'obj/'],
  change: change('update')
};

const applied = {
  runId: 'run-gi-1',
  kind: 'security',
  outcome: 'completed',
  files: [{ path: '.gitignore', op: 'update', status: 'applied' }],
  error: null
};

const snapshot = (runId: string, result: object) => ({
  runId,
  projectId,
  kind: 'security',
  state: 'completed',
  lastSeq: 3,
  events: [],
  result
});

/** O motor responde já com a execução terminada: o cartão não depende da ordem dos eventos. */
function fakeEngine(plans: object[], failPlan = false) {
  const calls: { method: string; params: Record<string, unknown> }[] = [];
  let planned = 0;
  const client: EngineClient = {
    async request(method, params, schema) {
      calls.push({ method, params: params as Record<string, unknown> });
      if (method === 'gitignore.plan' && failPlan) throw new EngineError('INTERNAL', 'falhou');
      const runId = (params as { runId?: string }).runId;
      const reply: Record<string, unknown> = {
        'gitignore.plan': plans[Math.min(planned++, plans.length - 1)],
        'gitignore.apply': { runId: 'run-gi-1' },
        'harness.revert': { runId: 'run-rev-1' },
        'run.snapshot': snapshot(runId ?? '', runId === 'run-gi-1' ? applied : { outcome: 'completed' })
      };
      return schema.parse(reply[method]);
    },
    async onEvent() {
      return () => undefined;
    }
  };
  return { client, calls };
}

const renderCard = (client: EngineClient) =>
  render(
    <AppProviders>
      <GitIgnoreCard client={client} projectId={projectId} />
    </AppProviders>
  );

describe('Cartão do .gitignore', () => {
  it('ok: mostra Protegido, as stacks vistas e nenhuma ação de gravar', async () => {
    const { container } = renderCard(fakeEngine([base]).client);

    const card = await screen.findByRole('region', { name: '.gitignore' });
    expect(within(card).getByText('Protegido')).toBeInTheDocument();
    expect(card).toHaveTextContent('Stacks vistas: Node.');
    expect(within(card).queryByRole('button', { name: 'Revisar e aplicar' })).not.toBeInTheDocument();
    expect(within(card).queryByText(/Já versionado/)).not.toBeInTheDocument();
    await expectNoA11yViolations(container);
  });

  it('create: avisa que o arquivo será criado e oferece revisar', async () => {
    renderCard(
      fakeEngine([{ ...base, planId: 'gi-1', state: 'create', added: ['node_modules/'], change: change('create') }])
        .client
    );

    const card = await screen.findByRole('region', { name: '.gitignore' });
    expect(within(card).getByText('Será criado')).toBeInTheDocument();
    expect(within(card).getByRole('button', { name: 'Revisar e aplicar' })).toBeInTheDocument();
  });

  it('complement: conta as regras, lista o que entra e só mostra a diferença ao revisar', async () => {
    const { container } = renderCard(fakeEngine([complement]).client);

    const card = await screen.findByRole('region', { name: '.gitignore' });
    expect(within(card).getByText('Será complementado com 2 regras')).toBeInTheDocument();
    expect(card).toHaveTextContent('Stacks vistas: Node, .NET.');
    expect(
      within(within(card).getByRole('list', { name: 'Regras que entram' }))
        .getAllByRole('listitem')
        .map((item) => item.textContent)
    ).toEqual(['bin/', 'obj/']);
    expect(within(card).queryByLabelText('Diferenças em .gitignore')).not.toBeInTheDocument();

    await userEvent.click(within(card).getByRole('button', { name: 'Revisar e aplicar' }));
    expect(within(card).getByLabelText('Diferenças em .gitignore')).toHaveTextContent('+bin/');
    await expectNoA11yViolations(container);
  });

  it('blocked: diz que não mexe no arquivo, com o motivo, e não oferece gravar', async () => {
    renderCard(
      fakeEngine([
        { ...base, state: 'blocked', message: 'O .gitignore tem uma codificação que o Spock não reescreve.' }
      ]).client
    );

    const card = await screen.findByRole('region', { name: '.gitignore' });
    expect(within(card).getByText('Não mexo neste arquivo')).toBeInTheDocument();
    expect(card).toHaveTextContent('codificação que o Spock não reescreve');
    expect(within(card).queryByRole('button', { name: 'Revisar e aplicar' })).not.toBeInTheDocument();
  });

  it('versionado indevido: lista caminho, regra e contagem, mostra o comando e avisa que o Spock não roda', async () => {
    const command = 'git rm -r --cached -- backend/bin/ frontend/node_modules/';
    renderCard(
      fakeEngine([
        {
          ...base,
          tracked: [
            { path: 'backend/bin/', rule: 'bin/', kind: 'generated', files: 12 },
            { path: 'frontend/node_modules/', rule: 'node_modules/', kind: 'generated', files: 1 }
          ],
          removeCommand: command
        }
      ]).client
    );

    const section = await screen.findByRole('region', { name: 'Já versionado e devia estar ignorado' });
    const rows = within(
      within(section).getByRole('list', { name: 'Já versionado e devia estar ignorado' })
    ).getAllByRole('listitem');
    expect(rows[0]).toHaveTextContent('backend/bin/');
    expect(rows[0]).toHaveTextContent('regra bin/ · gerado · 12 arquivos');
    expect(rows[1]).toHaveTextContent('1 arquivo');
    expect(within(section).getByLabelText('Comando para tirar do git')).toHaveTextContent(command);
    expect(section).toHaveTextContent('O Spock não remove nada do git por você: rode o comando só depois de conferir.');
    expect(within(section).getByRole('button', { name: 'Copiar comando' })).toBeInTheDocument();
  });

  it('diz de forma discreta quando o git não respondeu', async () => {
    renderCard(fakeEngine([{ ...base, trackedRead: false }]).client);

    expect(await screen.findByText(/Não foi possível consultar o git/)).toBeInTheDocument();
    expect(screen.queryByText('Já versionado e devia estar ignorado')).not.toBeInTheDocument();
  });

  it('aplicar só depois de confirmar, com o planId, e relê o estado; depois dá para desfazer', async () => {
    const engine = fakeEngine([complement, { ...base, stacks: complement.stacks }]);
    renderCard(engine.client);

    await userEvent.click(await screen.findByRole('button', { name: 'Revisar e aplicar' }));
    await userEvent.click(screen.getByRole('button', { name: 'Aplicar o .gitignore' }));
    expect(engine.calls.some((call) => call.method === 'gitignore.apply')).toBe(false);
    await userEvent.click(screen.getByRole('button', { name: 'Aplicar' }));

    expect(await screen.findByText('.gitignore gravado')).toBeInTheDocument();
    expect(engine.calls.find((call) => call.method === 'gitignore.apply')?.params).toEqual({
      projectId,
      planId: 'gi-123'
    });
    expect(await screen.findByText('Protegido')).toBeInTheDocument();
    expect(engine.calls.filter((call) => call.method === 'gitignore.plan')).toHaveLength(2);

    await userEvent.click(screen.getByRole('button', { name: 'Desfazer' }));
    await userEvent.click(screen.getByRole('button', { name: 'Desfazer' }));
    expect(await screen.findByText('Gravação desfeita')).toBeInTheDocument();
    expect(engine.calls.find((call) => call.method === 'harness.revert')?.params).toEqual({
      projectId,
      runId: 'run-gi-1'
    });
  });

  it('erro do motor ao montar: uma linha discreta, sem derrubar a tela', async () => {
    const engine = fakeEngine([base], true);
    renderCard(engine.client);

    expect(await screen.findByText(/Não foi possível consultar o .gitignore agora/)).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: '.gitignore' })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Tentar de novo' })).toBeInTheDocument();
  });
});
