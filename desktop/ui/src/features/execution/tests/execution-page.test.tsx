import agentFixture from '@contracts/fixtures/taskenv/agent.json';
import preflightFixture from '@contracts/fixtures/golden/integration-preflight.json';
import handoffFixture from '@contracts/fixtures/golden/quality-handoff.json';
import prepareCommentFixture from '@contracts/fixtures/golden/pr-ops-prepare-comment.json';
import readinessFixture from '@contracts/fixtures/golden/task-readiness-view.json';
import syncFixture from '@contracts/fixtures/golden/pipeline-task-sync.json';
import pullRequestDetail from '@contracts/fixtures/golden/pullrequest-detail.json';
import readyFixture from '@contracts/fixtures/golden/repo-prepare-ready.json';
import resolveFixture from '@contracts/fixtures/golden/repo-resolve.json';
import runDetailFixture from '@contracts/fixtures/runs/run-detail.json';
import { act, cleanup, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, useLocation } from 'react-router';
import { describe, expect, it, vi } from 'vitest';

import { AgentLauncherProvider, type AgentLauncher } from '@/features/terminal';
import { EngineError, type EngineClient } from '@/shared/api';
import type { RunEvent } from '@/shared/schema';
import { AppProviders } from '@/shared/components';
import { saveUsageProfiles, type UsageProfileId } from '@/shared/usage-profile';
import { expectNoA11yViolations } from '@/test/a11y';

import { ExecutionPage, workflowSnapshotSchema, type WorkflowSnapshot } from '../execution-page';

/** A conferência prévia sem nada essencial faltando (o que a fixture do motor traz, com o que faltava já resolvido). */
const PREFLIGHT_CLEAR = {
  preflight: {
    ...preflightFixture.preflight,
    canProceed: true,
    blocking: [],
    capabilities: preflightFixture.preflight.capabilities.map((item) =>
      item.status === 'missing' ? { ...item, status: 'ok', reason: null, fix: null, target: null } : item
    )
  }
};

const paused: WorkflowSnapshot = {
  runId: 'run-1',
  projectId: 'p-aaaaaaaaaaaa',
  kind: 'workflow',
  state: 'awaiting_approval',
  lastSeq: 1,
  events: [{ seq: 1, type: 'agent.completed', data: { agentId: 'architecture' } }],
  result: null
};

const done: WorkflowSnapshot = {
  ...paused,
  state: 'completed_with_limitations',
  result: {
    kind: 'workflow',
    summary: '1 etapa(s). Stacks detectadas: 1. Trechos: 1.',
    evidence: [{ filePath: 'docs/nota.md', excerpt: 'trecho visível', chunkId: 'docs/nota.md#1' }],
    limitations: [{ code: 'JUDGE_NOT_RUN', message: 'O juiz por modelo não é o veredito desta fase.' }],
    impact: { schema: 'engineering.impact.v1', areas: ['servico'], risks: [], evidence: ['docs/nota.md#1'] }
  }
};

/** Uma resposta pode ser fixa ou calculada a cada chamada (a busca do PR muda depois da sincronização). */
type Reply = unknown | ((params: unknown) => unknown);

function clientFor(
  first: WorkflowSnapshot,
  second?: WorkflowSnapshot,
  replies: Record<string, Reply> = {}
): EngineClient & { calls: string[]; resumes: unknown[] } {
  const calls: string[] = [];
  const resumes: unknown[] = [];
  let reads = 0;
  return {
    calls,
    resumes,
    async request(method, params, schema) {
      if (method !== 'model.status' && method !== 'aitool.list') calls.push(method);
      if (method in replies) {
        const reply = replies[method];
        return schema.parse(typeof reply === 'function' ? reply(params) : reply);
      }
      if (method === 'workflow.resume') resumes.push(params);
      if (method === 'run.snapshot') {
        reads += 1;
        return schema.parse(reads === 1 ? first : (second ?? first));
      }
      if (method === 'workflow.resume') return schema.parse({ runId: first.runId });
      throw new Error(method);
    },
    async onEvent() {
      return () => undefined;
    }
  };
}

describe('Execução · leitura que falha', () => {
  it('oferece tentar de novo e o caminho de volta, e a nova tentativa recupera a página', async () => {
    let reads = 0;
    const client: EngineClient = {
      async request(method, _params, schema) {
        if (method !== 'run.snapshot') throw new Error(method);
        reads += 1;
        if (reads === 1) throw new Error('motor ocupado');
        return schema.parse(paused);
      },
      async onEvent() {
        return () => undefined;
      }
    };
    render(
      <AppProviders>
        <MemoryRouter>
          <ExecutionPage runId="run-1" client={client} />
        </MemoryRouter>
      </AppProviders>
    );

    expect(await screen.findByText('Não foi possível ler esta execução.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Voltar para Execuções' })).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Tentar de novo' }));

    expect(await screen.findByText('Aguardando aprovação')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });
});

describe('Execução · leitura que falha, o motivo', () => {
  function renderFailing(error: unknown) {
    const client: EngineClient = {
      async request() {
        throw error;
      },
      async onEvent() {
        return () => undefined;
      }
    };
    render(
      <AppProviders>
        <MemoryRouter>
          <ExecutionPage runId="run-1" client={client} />
        </MemoryRouter>
      </AppProviders>
    );
  }

  it('diz que a execução não foi encontrada em vez do aviso genérico', async () => {
    renderFailing(new EngineError('RUN_NOT_FOUND', 'Execução não encontrada.'));

    expect(await screen.findByText(/não foi encontrada nos projetos autorizados/)).toBeInTheDocument();
    expect(screen.queryByText('Não foi possível ler esta execução.')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Voltar para Execuções' })).toBeInTheDocument();
  });

  it('acrescenta o texto do motor quando o erro é outro', async () => {
    renderFailing(new EngineError('ENGINE_BUSY', 'O motor está ocupado.'));

    expect(await screen.findByText('Não foi possível ler esta execução. O motor está ocupado.')).toBeInTheDocument();
  });

  it('um retrato fora do formato vira uma mensagem que pede atualizar o app', async () => {
    renderFailing(new EngineError('INVALID_RESPONSE', 'O motor respondeu num formato inesperado.'));

    expect(await screen.findByText(/formato que esta tela não entende/)).toBeInTheDocument();
  });
});

describe('Execução · lida do histórico depois de reiniciar o app', () => {
  // Como o motor devolve uma execução que só existe em disco: sem resumo, trechos sem texto e o motivo do diário.
  const restored: WorkflowSnapshot = workflowSnapshotSchema.parse({
    runId: 'run-1',
    projectId: 'p-aaaaaaaaaaaa',
    kind: 'workflow',
    state: 'failed',
    lastSeq: 3,
    events: [
      { seq: 0, type: 'workflow.started', data: {} },
      {
        seq: 1,
        type: 'context.retrieved',
        data: { chunkId: 'docs/nota.md#1', filePath: 'docs/nota.md', hash: 'a'.repeat(64), score: 0.03 }
      },
      { seq: 2, type: 'run.completed', data: { state: 'failed', kind: 'workflow' } }
    ],
    result: {
      kind: 'workflow',
      summary: '',
      evidence: [
        { filePath: 'docs/nota.md', excerpt: '', chunkId: 'docs/nota.md#1', hash: 'a'.repeat(64), score: 0.03 }
      ],
      limitations: [],
      error: { code: 'ENGINE_RESTARTED', message: 'O motor foi reiniciado enquanto a execução estava em andamento.' }
    }
  });

  it('abre com o motivo da falha e os trechos, sem o texto que não ficou guardado', async () => {
    render(
      <AppProviders>
        <MemoryRouter>
          <ExecutionPage runId="run-1" client={clientFor(restored)} />
        </MemoryRouter>
      </AppProviders>
    );

    expect(await screen.findByText('A execução falhou')).toBeInTheDocument();
    expect(screen.getByText(/O motor foi reiniciado/)).toBeInTheDocument();
    expect(screen.getByText('docs/nota.md')).toBeInTheDocument();
    expect(screen.queryByText('Não foi possível ler esta execução.')).not.toBeInTheDocument();
  });
});

describe('Execução', () => {
  it('mostra o agente que de fato concluiu e pede aprovação', async () => {
    const client = clientFor(paused);
    const { container } = render(
      <AppProviders>
        <MemoryRouter>
          <ExecutionPage runId="run-1" client={client} />
        </MemoryRouter>
      </AppProviders>
    );

    expect(await screen.findByRole('heading', { name: 'Execução' })).toBeInTheDocument();
    expect(screen.getByText('Aguardando aprovação')).toBeInTheDocument();
    expect(screen.getByTestId('execution-presence')).toHaveTextContent('Aguardando a sua aprovação');
    expect(screen.getByText('Arquitetura concluiu')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Aprovar' })).toBeEnabled();
    await expectNoA11yViolations(container);
  });

  it('aprova e então mostra evidência, impacto e limitação reais', async () => {
    const client = clientFor(paused, done);
    render(
      <AppProviders>
        <MemoryRouter>
          <ExecutionPage runId="run-1" client={client} />
        </MemoryRouter>
      </AppProviders>
    );
    await userEvent.click(await screen.findByRole('button', { name: 'Aprovar' }));

    expect(await screen.findByText('Concluído com limitações')).toBeInTheDocument();
    expect(screen.getByText('docs/nota.md')).toBeInTheDocument();
    expect(screen.getByText('trecho visível')).toBeInTheDocument();
    expect(screen.getByText('Serviço')).toBeInTheDocument();
    expect(screen.getByText('O juiz por modelo não é o veredito desta fase.')).toBeInTheDocument();
    // A análise terminou: a tela também pergunta ao motor se há agente trabalhando na tarefa.
    expect(client.calls).toEqual(['run.snapshot', 'workflow.resume', 'run.snapshot', 'taskenv.agent']);
    expect(screen.queryByRole('button', { name: 'Aprovar' })).not.toBeInTheDocument();
  });

  it('acompanha os eventos ao vivo e recupera a lacuna pelo sinceSeq', async () => {
    const running: WorkflowSnapshot = {
      runId: 'run-1',
      projectId: 'p-aaaaaaaaaaaa',
      kind: 'workflow',
      state: 'running',
      lastSeq: 0,
      events: [{ seq: 0, type: 'workflow.started', data: {} }],
      result: null
    };
    const snapshots: Array<Record<string, unknown>> = [];
    let emit: (event: RunEvent) => void = () => undefined;
    const client: EngineClient = {
      async request(method, params, schema) {
        if (method !== 'run.snapshot') throw new Error(method);
        snapshots.push(params);
        if (params.sinceSeq === undefined) return schema.parse(running);
        if (params.sinceSeq === 1) {
          return schema.parse({
            ...running,
            lastSeq: 3,
            events: [
              { seq: 2, type: 'context.retrieved', data: { filePath: 'docs/nota.md' } },
              { seq: 3, type: 'agent.completed', data: { agentId: 'architecture' } }
            ]
          });
        }
        return schema.parse({ ...done, lastSeq: 5, events: [] });
      },
      async onEvent(handler) {
        emit = handler;
        return () => undefined;
      }
    };
    const event = (seq: number, type: string, data: Record<string, unknown> = {}): RunEvent => ({
      v: 1,
      kind: 'event',
      runId: 'run-1',
      seq,
      type,
      data
    });

    render(
      <AppProviders>
        <MemoryRouter>
          <ExecutionPage runId="run-1" client={client} />
        </MemoryRouter>
      </AppProviders>
    );
    expect(await screen.findByText('Execução iniciada')).toBeInTheDocument();

    act(() => emit(event(1, 'agent.started', { agentId: 'architecture' })));
    act(() => emit(event(1, 'agent.started', { agentId: 'architecture' })));
    expect(screen.getAllByText('Arquitetura começou')).toHaveLength(1);

    act(() => emit(event(3, 'agent.completed', { agentId: 'architecture' })));
    expect(await screen.findByText('Trecho recuperado de docs/nota.md')).toBeInTheDocument();
    expect(screen.getAllByText('Arquitetura concluiu')).toHaveLength(1);
    expect(snapshots[1]).toEqual({ runId: 'run-1', sinceSeq: 1 });

    act(() => emit(event(4, 'run.completed', { state: 'completed_with_limitations' })));
    expect(await screen.findByText('trecho visível')).toBeInTheDocument();
    expect(screen.getByText('Concluído com limitações')).toBeInTheDocument();
    // A linha do tempo é detalhe técnico: mora na aba própria.
    await userEvent.click(screen.getByRole('tab', { name: 'Detalhes técnicos' }));
    expect(screen.getByRole('list', { name: 'O que aconteceu' }).querySelectorAll('li')).toHaveLength(4);
  });

  it('liga a escuta antes do primeiro retrato e avisa quando a escuta falha', async () => {
    const order: string[] = [];
    const client: EngineClient = {
      async request(method, _params, schema) {
        order.push(method);
        return schema.parse(paused);
      },
      async onEvent() {
        order.push('listen');
        throw new Error('sem host');
      }
    };
    render(
      <AppProviders>
        <MemoryRouter>
          <ExecutionPage runId="run-1" client={client} />
        </MemoryRouter>
      </AppProviders>
    );

    expect(await screen.findByText('Não foi possível acompanhar os eventos desta execução.')).toBeInTheDocument();
    expect(order).toEqual(['listen', 'run.snapshot']);
  });

  it('não inventa evidência quando o resultado não traz nenhuma', async () => {
    const empty = clientFor({
      ...done,
      events: [],
      result: { ...done.result!, evidence: [], impact: undefined }
    });
    render(
      <AppProviders>
        <MemoryRouter>
          <ExecutionPage runId="run-1" client={empty} />
        </MemoryRouter>
      </AppProviders>
    );

    expect(await screen.findByText('Nenhuma evidência nesta execução.')).toBeInTheDocument();
    expect(screen.queryByText('Arquitetura concluiu')).not.toBeInTheDocument();
  });

  it('mostra o uso do modelo, contado pelo motor, só quando a execução usou modelo', async () => {
    const used = clientFor({
      ...done,
      result: { ...done.result!, usage: { modelCalls: 2, inputTokens: 900, outputTokens: 300 } }
    });
    const { unmount } = render(
      <AppProviders>
        <MemoryRouter>
          <ExecutionPage runId="run-1" client={used} />
        </MemoryRouter>
      </AppProviders>
    );

    expect(await screen.findByText('Uso do modelo')).toBeInTheDocument();
    expect(screen.getByText(/2 chamada\(s\) · 900 tokens de entrada · 300 de saída/)).toBeInTheDocument();
    unmount();

    render(
      <AppProviders>
        <MemoryRouter>
          <ExecutionPage runId="run-1" client={clientFor(done)} />
        </MemoryRouter>
      </AppProviders>
    );
    expect(await screen.findByText('Concluído com limitações')).toBeInTheDocument();
    expect(screen.queryByText('Uso do modelo')).not.toBeInTheDocument();
  });

  it('mostra a opinião do juiz por modelo como registro, com notas, justificativa e o modelo, sem decidir o resultado', async () => {
    const judged = clientFor({
      ...done,
      result: {
        ...done.result!,
        evaluation: {
          verdict: 'deterministic',
          judge: 'failed',
          tokens: 790,
          judgment: {
            criteriaVersion: '1',
            scores: { plan_quality: 2, context_fit: 4, request_fit: 5 },
            rationale: 'O plano é genérico demais.',
            evidence: ['docs/nota.md#1'],
            model: 'gpt-4o-mini',
            modelVersion: 'gpt-4o-mini-2024-07-18'
          }
        }
      }
    });
    render(
      <AppProviders>
        <MemoryRouter>
          <ExecutionPage runId="run-1" client={judged} />
        </MemoryRouter>
      </AppProviders>
    );

    await userEvent.click(await screen.findByRole('tab', { name: /^Evidências e avaliação/ }));
    expect(screen.getByRole('heading', { name: 'Como isto foi verificado' })).toBeVisible();
    expect(screen.getByText('Avaliação por modelo')).toBeVisible();
    expect(screen.getByText(/Quem decide: regras que o Spock confere/)).toBeVisible();
    expect(screen.getByText(/Ela não decide o resultado da execução/)).toBeVisible();
    expect(screen.getByText('Algum critério ficou abaixo da nota mínima.')).toBeVisible();
    expect(screen.getByText('Qualidade do plano')).toBeVisible();
    expect(screen.getByText('2 de 5 (abaixo do mínimo)')).toBeVisible();
    expect(screen.getByText('5 de 5')).toBeVisible();
    expect(screen.getByText('Tokens da avaliação: 790')).toBeVisible();
    // A justificativa vem recolhida: é leitura de quem quer entender a nota.
    expect(screen.getByText('O plano é genérico demais.')).not.toBeVisible();
    await userEvent.click(screen.getByText('Ver a justificativa'));
    expect(screen.getByText('O plano é genérico demais.')).toBeVisible();
    expect(screen.getByText(/gpt-4o-mini-2024-07-18/)).toBeVisible();
    // O estado da execução continua o do veredito determinístico.
    expect(screen.getByText('Concluído com limitações')).toBeInTheDocument();
  });

  it('sem opinião do juiz a avaliação aparece como não executada, e os eventos de avaliação ganham frases', async () => {
    const client = clientFor({
      ...done,
      result: {
        ...done.result!,
        evaluation: { verdict: 'deterministic', judge: 'not_run', tokens: 0 }
      },
      events: [
        { seq: 0, type: 'eval.started', data: { evalId: 'EV-JUDGE-001', kind: 'model' } },
        { seq: 1, type: 'eval.completed', data: { evalId: 'EV-JUDGE-001', kind: 'model', outcome: 'not_run' } },
        { seq: 2, type: 'eval.completed', data: { evalId: 'EV-CONFIG-001', kind: 'deterministic', outcome: 'passed' } }
      ]
    });
    render(
      <AppProviders>
        <MemoryRouter>
          <ExecutionPage runId="run-1" client={client} />
        </MemoryRouter>
      </AppProviders>
    );

    expect(await screen.findByText('Avaliando o resultado com o juiz por modelo')).toBeInTheDocument();
    expect(screen.getByText('O juiz por modelo não rodou')).toBeInTheDocument();

    await userEvent.click(screen.getByRole('tab', { name: /^Evidências e avaliação/ }));
    expect(screen.getByText('Avaliação por modelo')).toBeVisible();
    expect(screen.getByText('Não executada')).toBeVisible();
    expect(screen.queryByRole('meter')).not.toBeInTheDocument();
  });

  const proposing: WorkflowSnapshot = {
    ...paused,
    events: [
      ...paused.events,
      {
        seq: 2,
        type: 'approval.required',
        data: {
          approvalId: 'apr-0123456789ab',
          executionId: 'ex-0123456789ab',
          actions: [
            {
              id: 'act-decisao-impacto',
              kind: 'file.write',
              summary: 'Registrar a decisão de arquitetura',
              target: '.mariliz/decisions/ex-0123456789ab-impacto.md'
            }
          ]
        }
      }
    ]
  };

  it('lista as ações propostas desmarcadas e aprovar sem marcar não manda nenhuma ação ao motor', async () => {
    const client = clientFor(proposing, done);
    render(
      <AppProviders>
        <MemoryRouter>
          <ExecutionPage runId="run-1" client={client} />
        </MemoryRouter>
      </AppProviders>
    );

    const action = await screen.findByRole('checkbox', { name: /Registrar a decisão de arquitetura/ });
    expect(action).not.toBeChecked();
    expect(screen.getByText('.mariliz/decisions/ex-0123456789ab-impacto.md')).toBeInTheDocument();
    expect(screen.getByText(/Nada é gravado no projeto sem a sua aprovação/)).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Aprovar sem executar ações' }));

    expect(client.resumes).toEqual([{ projectId: 'p-aaaaaaaaaaaa', runId: 'run-1' }]);
  });

  it('marcar a ação manda o identificador da aprovação e a ação, e o botão diz o que vai acontecer', async () => {
    const client = clientFor(proposing, done);
    render(
      <AppProviders>
        <MemoryRouter>
          <ExecutionPage runId="run-1" client={client} />
        </MemoryRouter>
      </AppProviders>
    );

    await userEvent.click(await screen.findByRole('checkbox', { name: /Registrar a decisão de arquitetura/ }));
    await userEvent.click(screen.getByRole('button', { name: 'Aprovar e executar as ações marcadas' }));

    expect(client.resumes).toEqual([
      {
        projectId: 'p-aaaaaaaaaaaa',
        runId: 'run-1',
        approvalId: 'apr-0123456789ab',
        actionIds: ['act-decisao-impacto']
      }
    ]);
  });

  it('depois de concluir mostra o que aconteceu com cada ação, como o motor registrou', async () => {
    const finished = clientFor({
      ...done,
      result: {
        ...done.result!,
        actions: [
          {
            id: 'act-decisao-impacto',
            kind: 'file.write',
            summary: 'Registrar a decisão de arquitetura',
            target: '.mariliz/decisions/ex-0123456789ab-impacto.md',
            status: 'conflict'
          }
        ]
      }
    });
    render(
      <AppProviders>
        <MemoryRouter>
          <ExecutionPage runId="run-1" client={finished} />
        </MemoryRouter>
      </AppProviders>
    );

    expect(await screen.findByRole('heading', { name: 'Ações' })).toBeInTheDocument();
    expect(screen.getByText(/já existe um arquivo diferente neste caminho/)).toBeInTheDocument();
  });

  it('mostra a falha da execução (o resultado de falha não traz resumo) e a tela passa no axe', async () => {
    // O schema precisa aceitar o resultado de falha como o motor o envia: `parse` falha se o resumo voltar a ser obrigatório.
    const failed = workflowSnapshotSchema.parse({
      ...paused,
      state: 'failed',
      events: [
        { seq: 0, type: 'workflow.started', data: {} },
        { seq: 1, type: 'agent.started', data: { agentId: 'planning', agentVersion: '1' } }
      ],
      // Como o motor grava a falha: sem `summary`, só o código e a mensagem.
      result: { kind: 'workflow', error: { code: 'AI_RUNTIME_UNAVAILABLE', message: 'O runtime de IA não respondeu.' } }
    });
    const { container } = render(
      <AppProviders>
        <MemoryRouter>
          <ExecutionPage runId="run-1" client={clientFor(failed)} />
        </MemoryRouter>
      </AppProviders>
    );

    expect(await screen.findByText('A execução falhou')).toBeInTheDocument();
    expect(screen.getByText('O runtime de IA não respondeu.')).toBeInTheDocument();
    expect(screen.getByText(/Você pode iniciar o pedido de novo/)).toBeInTheDocument();
    expect(screen.getByText('AI_RUNTIME_UNAVAILABLE')).toBeInTheDocument();
    expect(screen.getByText('Planejamento').closest('li')).toHaveTextContent('Falhou');
    await expectNoA11yViolations(container);
  });

  it('não inventa nada: sem eventos e sem resultado só há o estado', async () => {
    const bare = clientFor({ ...paused, state: 'running', events: [], result: null });
    render(
      <AppProviders>
        <MemoryRouter>
          <ExecutionPage runId="run-1" client={bare} />
        </MemoryRouter>
      </AppProviders>
    );

    expect(await screen.findByText('Execução')).toBeInTheDocument();
    for (const heading of [
      'Etapas',
      'O que aconteceu',
      'Evidências',
      'Impacto técnico',
      'Limitações',
      'Avaliação por modelo'
    ]) {
      expect(screen.queryByRole('heading', { name: heading })).not.toBeInTheDocument();
    }
    expect(screen.queryByText('Nenhuma evidência nesta execução.')).not.toBeInTheDocument();
  });

  it('mostra as etapas que os eventos anunciaram e os trechos com origem, mesmo antes do resultado', async () => {
    const hash = 'a'.repeat(64);
    const live = clientFor({
      ...paused,
      state: 'running',
      events: [
        { seq: 0, type: 'context.retrieval.started', data: {} },
        {
          seq: 1,
          type: 'context.retrieved',
          data: { chunkId: 'docs/nota.md#1', filePath: 'docs/nota.md', hash, score: 2.345 }
        },
        { seq: 2, type: 'agent.started', data: { agentId: 'planning', agentVersion: '1' } }
      ],
      result: null
    });
    render(
      <AppProviders>
        <MemoryRouter>
          <ExecutionPage runId="run-1" client={live} />
        </MemoryRouter>
      </AppProviders>
    );

    expect(await screen.findByText(/^Etapas \(/)).toBeInTheDocument();
    expect(screen.getByText('Como funciona')).toBeInTheDocument();
    expect(screen.getByRole('list', { name: 'Resumo da execução' })).toBeInTheDocument();
    expect(screen.getByText('Como ler este resumo')).toBeInTheDocument();
    expect(screen.getByText('Contexto do projeto').closest('li')).toHaveTextContent('1 trecho(s) recuperado(s)');
    expect(screen.getByText('Planejamento').closest('li')).toHaveTextContent('Em andamento · Versão 1');
    const evidence = screen.getByText('docs/nota.md').closest('li')!;
    expect(evidence).toHaveTextContent('Trecho docs/nota.md#1 · versão aaaaaaaaaaaa');
    expect(screen.getByText('O texto de cada trecho aparece quando a execução termina.')).toBeInTheDocument();
    // Nenhum evento de aprovação, avaliação ou fim: nada disso aparece.
    // (A trilha de cima mostra o caminho inteiro, com o que ainda não aconteceu como "Ainda não começou"; o registro não.)
    const ledger = within(screen.getByRole('list', { name: /^Etapas \(/ }));
    expect(ledger.queryByText('Aprovação')).not.toBeInTheDocument();
    expect(ledger.queryByText('Avaliação')).not.toBeInTheDocument();
    expect(ledger.queryByText('Resultado')).not.toBeInTheDocument();
  });

  it('o painel de cima diz onde está, mostra o que fazer e guarda a explicação no painel lateral', async () => {
    window.localStorage.clear();
    window.localStorage.setItem(
      'spock.run-requests.v1',
      JSON.stringify([
        {
          runId: 'run-1',
          request: { goal: 'Adicionar timeout', impact: true, requiresApproval: false, useModel: true }
        }
      ])
    );
    const client = clientFor({
      ...done,
      events: [{ seq: 1, type: 'agent.completed', data: { agentId: 'architecture' } }]
    });
    render(
      <AppProviders>
        <MemoryRouter>
          <ExecutionPage runId="run-1" client={client} />
        </MemoryRouter>
      </AppProviders>
    );

    const guide = within(await screen.findByRole('region', { name: 'Onde estamos' }));
    expect(guide.getByRole('heading', { name: 'Análise concluída' })).toBeInTheDocument();
    expect(guide.getByText('Sem modelo')).toBeInTheDocument();
    expect(guide.getByRole('button', { name: 'Ver o resultado' })).toBeInTheDocument();
    expect(guide.getByRole('button', { name: 'Novo pedido' })).toBeInTheDocument();
    // O texto longo não está na tela até a pessoa abrir o painel.
    expect(screen.queryByText('Adicionar timeout')).not.toBeInTheDocument();

    await userEvent.click(guide.getByRole('button', { name: 'Entender esta execução' }));
    expect(await screen.findByText('Adicionar timeout')).toBeInTheDocument();
    expect(screen.getByText(/Você pediu o modelo, mas esta execução não registrou chamadas a ele/)).toBeInTheDocument();
    window.localStorage.clear();
  });

  describe('implementar com o agente', () => {
    const claude = {
      id: 'claude-code',
      name: 'Claude Code',
      binary: 'claude',
      installed: true,
      version: null,
      harnessSupport: true
    };
    const delivery = (pullRequests: unknown[], limitations: string[] = []) => ({
      projectId: 'p-aaaaaaaaaaaa',
      generatedAt: '2026-12-10T12:00:00+00:00',
      complete: true,
      hasPullRequestSource: true,
      pullRequests,
      limitations
    });
    const pullRequest = {
      source: 'github',
      number: '11',
      title: 'APP-123 Corrigir o timeout',
      state: 'open',
      url: 'https://example.test/pull/11',
      headBranch: 'spock/fix/APP-123-corrigir-o-timeout',
      baseBranch: 'master',
      updatedAt: '2026-12-10T12:00:00+00:00',
      matchedBy: 'branch',
      mergeableState: 'clean',
      changedFiles: 3,
      checks: { read: true, total: 2, passed: 2, failed: 0, running: 0, combinedStatus: null },
      reviews: { approved: 0, changesRequested: 0, pending: 1 }
    };
    const NOT_FOUND = delivery([], ['Nenhuma fonte com pull requests está ligada a este projeto.']);
    const syncedLink = {
      id: 'int-1',
      projectId: 'p-aaaaaaaaaaaa',
      connectionId: 'conn-1',
      provider: 'github',
      scope: { resource: 'org/repo', resourceName: 'org/repo', dataKinds: ['issues', 'pullRequests'] },
      policy: { feedsKnowledge: false, ide: 'none' },
      linkedAt: '2026-12-01T00:00:00+00:00',
      connectionName: 'GitHub',
      connectionStatus: 'connected',
      checkpoint: null,
      syncing: false,
      lastSync: null,
      items: { total: 0, byKind: {}, byStatusCategory: {}, lastSyncedAt: null }
    };
    const SYNCED = {
      sync: {
        id: 's-1',
        startedAt: '2026-12-10T12:00:00+00:00',
        finishedAt: '2026-12-10T12:00:01+00:00',
        status: 'succeeded',
        incremental: true,
        pages: 1,
        fetched: 1,
        created: 0,
        updated: 1,
        unchanged: 0,
        error: null
      }
    };

    function open(
      tools: unknown[],
      replies: Record<string, Reply> = {},
      handedOff = false,
      launcher: AgentLauncher | null = null
    ) {
      window.localStorage.clear();
      if (handedOff) window.localStorage.setItem('spock.run-handoffs.v1', JSON.stringify(['run-1']));
      window.localStorage.setItem(
        'spock.run-requests.v1',
        JSON.stringify([
          {
            runId: 'run-1',
            request: {
              goal: 'Atuar na tarefa APP-123: Corrigir o timeout',
              impact: true,
              requiresApproval: false,
              useModel: false
            }
          }
        ])
      );
      render(
        <AppProviders>
          <MemoryRouter>
            <AgentLauncherProvider value={launcher}>
              <ExecutionPage
                runId="run-1"
                client={clientFor(done, undefined, {
                  'aitool.list': { tools },
                  'management.taskdelivery': NOT_FOUND,
                  'integration.preflight': PREFLIGHT_CLEAR,
                  ...replies
                })}
              />
            </AgentLauncherProvider>
          </MemoryRouter>
        </AppProviders>
      );
    }

    it('leva a tarefa ao agente, copia o pedido e passa a pedir a conferência', async () => {
      open([claude]);
      const user = userEvent.setup();
      const guide = within(await screen.findByRole('region', { name: 'Onde estamos' }));
      expect(guide.getByRole('list', { name: 'Etapas do pedido' })).toHaveTextContent('Implementação');
      expect(guide.getByRole('list', { name: 'Etapas do pedido' })).toHaveTextContent('Entrega (PR)');

      await user.click(guide.getByRole('button', { name: 'Implementar com o agente' }));
      const card = within(await screen.findByTestId('agent-handoff'));
      expect(await card.findByText(/Pronto para usar: Claude Code/)).toBeInTheDocument();
      expect(card.getByText('Branch: spock/fix/APP-123-corrigir-o-timeout')).toBeInTheDocument();

      await user.click(card.getByRole('button', { name: 'Copiar pedido ao agente' }));
      const copied = await navigator.clipboard.readText();
      expect(copied).toContain('TAREFA: APP-123 - Corrigir o timeout');
      expect(copied).toContain('spock_work_item_context (key: APP-123)');
      expect(copied).toContain('Áreas afetadas:');

      expect(
        await screen.findByRole('heading', { name: 'Entregue ao agente: falta conferir a entrega' })
      ).toBeInTheDocument();
      expect(guide.getByRole('button', { name: 'Procurar o PR' })).toBeInTheDocument();
      expect(guide.getByRole('button', { name: 'Conferir a entrega' })).toBeInTheDocument();
      expect(window.localStorage.getItem('spock.run-handoffs.v1')).toContain('run-1');
      window.localStorage.clear();
    });

    describe('agente que roda fora do aplicativo, visto pelo motor', () => {
      const asked = (over: Record<string, unknown>) => ({ agent: { ...agentFixture.agent, ...over } });
      const working = asked({ status: 'working', pullRequest: null, finishedAt: null, summary: 'Plano pronto' });

      it('mostra a implementação em andamento sem a pessoa ter clicado em nada, e troca o gesto por "Ver o pedido ao agente"', async () => {
        open([claude], { 'taskenv.agent': working });
        const guide = within(await screen.findByRole('region', { name: 'Onde estamos' }));

        expect(await screen.findByRole('heading', { name: 'Implementação em andamento' })).toBeInTheDocument();
        expect(guide.getByRole('list', { name: 'Etapas do pedido' })).toHaveTextContent('Implementação em andamento');
        expect(guide.queryByRole('button', { name: 'Implementar com o agente' })).not.toBeInTheDocument();
        expect(guide.getByRole('button', { name: 'Ver o pedido ao agente' })).toBeInTheDocument();
        expect(guide.getByText('Agente trabalhando')).toBeInTheDocument();
        expect(window.localStorage.getItem('spock.run-handoffs.v1')).toBeNull();
      });

      it('sem sinal há 20 minutos, pede atenção sem prometer nada', async () => {
        open([claude], { 'taskenv.agent': asked({ status: 'stalled', pullRequest: null, finishedAt: null }) });

        expect(
          await screen.findByRole('heading', { name: 'O agente parou de dar sinal: precisa de atenção' })
        ).toBeInTheDocument();
        expect(screen.getByText('Agente sem sinal')).toBeInTheDocument();
      });

      it('com a falha avisada pelo agente, diz que ele não conseguiu terminar', async () => {
        open([claude], {
          'taskenv.agent': asked({ status: 'failed', pullRequest: null, summary: 'Testes não passam' })
        });

        expect(await screen.findByRole('heading', { name: 'O agente não conseguiu terminar' })).toBeInTheDocument();
      });

      it('concluído sem PR: implementação concluída e a entrega ainda por vir', async () => {
        open([claude], { 'taskenv.agent': asked({ status: 'completed', pullRequest: null }) });
        const guide = within(await screen.findByRole('region', { name: 'Onde estamos' }));

        expect(await screen.findByRole('heading', { name: 'Implementação concluída: falta o PR' })).toBeInTheDocument();
        expect(guide.getByRole('list', { name: 'Etapas do pedido' })).toHaveTextContent('Implementação concluída');
        expect(guide.getByRole('button', { name: 'Procurar o PR' })).toBeInTheDocument();
      });

      it('concluído com PR empilhado: mostra o PR aberto pela branch e a base que não é a principal', async () => {
        open([claude], { 'taskenv.agent': asked({}) });
        const guide = within(await screen.findByRole('region', { name: 'Onde estamos' }));

        expect(
          await screen.findByRole('heading', { name: 'PR #31 aberto: falta conferir e mesclar' })
        ).toBeInTheDocument();
        expect(guide.getByRole('list', { name: 'Etapas do pedido' })).toHaveTextContent('Entrega: PR aberto');
        expect(guide.getByText('Empilhado sobre spock/feat/APP-0-anterior')).toBeInTheDocument();
        expect(guide.queryByRole('button', { name: 'Implementar com o agente' })).not.toBeInTheDocument();
      });

      it('tarefa impedida: some o "Implementar com o agente", entra "Responder as perguntas" e o painel mostra o que falta', async () => {
        open([claude], { 'task.readiness.get': readinessFixture });
        const guide = within(await screen.findByRole('region', { name: 'Onde estamos' }));

        expect(await guide.findByRole('button', { name: 'Responder as perguntas da tarefa' })).toBeInTheDocument();
        expect(guide.queryByRole('button', { name: 'Implementar com o agente' })).not.toBeInTheDocument();
        expect(
          await screen.findByRole('heading', { name: 'Tarefa impedida: faltam respostas antes de implementar' })
        ).toBeInTheDocument();
        const panel = within(await screen.findByRole('region', { name: 'Tarefa impedida' }));
        expect(await panel.findByRole('list', { name: 'Perguntas em aberto' })).toBeInTheDocument();
        expect(screen.queryByTestId('agent-handoff')).not.toBeInTheDocument();
        window.localStorage.clear();
      });

      it('tarefa avaliada e liberada (sem pergunta obrigatória aberta): segue oferecendo implementar', async () => {
        open([claude], {
          'task.readiness.get': {
            ...readinessFixture,
            state: 'implementable',
            blockingOpen: 0,
            round: {
              ...readinessFixture.round,
              questions: readinessFixture.round.questions.map((question) => ({ ...question, status: 'answered' }))
            }
          }
        });
        const guide = within(await screen.findByRole('region', { name: 'Onde estamos' }));

        expect(await guide.findByRole('button', { name: 'Implementar com o agente' })).toBeInTheDocument();
        expect(guide.queryByRole('button', { name: 'Responder as perguntas da tarefa' })).not.toBeInTheDocument();
        window.localStorage.clear();
      });

      it('motor sem o método (versão anterior): a tela segue como sempre, oferecendo implementar', async () => {
        open([claude]);
        const guide = within(await screen.findByRole('region', { name: 'Onde estamos' }));

        expect(await guide.findByRole('button', { name: 'Implementar com o agente' })).toBeInTheDocument();
      });
    });

    it('segura a entrega enquanto falta algo essencial e só a libera quando a pessoa continua mesmo assim', async () => {
      open([claude], { 'integration.preflight': { preflight: preflightFixture.preflight } });
      const user = userEvent.setup();
      const guide = within(await screen.findByRole('region', { name: 'Onde estamos' }));

      await user.click(guide.getByRole('button', { name: 'Implementar com o agente' }));
      // A conferência vive dentro do cartão do ambiente: um bloco só, e o projeto só é lido depois que ela libera.
      const environment = within(await screen.findByTestId('repository-preparation'));
      const preflight = within(await environment.findByRole('region', { name: 'Antes de começar' }));
      await preflight.findByText('Falta algo essencial para esta tarefa');
      expect(screen.getAllByRole('heading', { level: 2, name: 'Ambiente da tarefa' })).toHaveLength(1);
      expect(environment.getByText(/depois que a conferência acima liberar a tarefa/)).toBeInTheDocument();
      expect(screen.queryByTestId('agent-handoff')).not.toBeInTheDocument();

      await user.click(preflight.getByRole('button', { name: 'Continuar mesmo assim' }));

      expect(await screen.findByTestId('agent-handoff')).toBeInTheDocument();
      expect(environment.queryByText(/depois que a conferência acima liberar a tarefa/)).not.toBeInTheDocument();
      window.localStorage.clear();
    });

    it('libera a entrega direto quando nada essencial falta', async () => {
      open([claude]);
      const user = userEvent.setup();
      const guide = within(await screen.findByRole('region', { name: 'Onde estamos' }));

      await user.click(guide.getByRole('button', { name: 'Implementar com o agente' }));

      expect(await screen.findByTestId('agent-handoff')).toBeInTheDocument();
      expect(screen.queryByRole('button', { name: 'Continuar mesmo assim' })).not.toBeInTheDocument();
      window.localStorage.clear();
    });

    it('o pedido copiado torna obrigatório o harness que o projeto já tem', async () => {
      const harness = {
        projectId: 'p-aaaaaaaaaaaa',
        state: 'configured',
        instructions: ['.claude/CLAUDE.md'],
        skills: ['tlc-spec-driven'],
        agents: [],
        rules: [],
        gates: ['scripts/check_commit.py'],
        hooks: false,
        specCycle: true,
        managedBySpock: false
      };
      open([claude], { 'taskenv.harness': { harness } });
      const user = userEvent.setup();
      const guide = within(await screen.findByRole('region', { name: 'Onde estamos' }));
      await user.click(guide.getByRole('button', { name: 'Implementar com o agente' }));
      const card = within(await screen.findByTestId('agent-handoff'));
      expect(await card.findByText(/Pronto para usar: Claude Code/)).toBeInTheDocument();

      await user.click(card.getByRole('button', { name: 'Copiar pedido ao agente' }));
      const copied = await navigator.clipboard.readText();
      expect(copied).toContain('HARNESS DO PROJETO (obrigatório');
      expect(copied).toContain('leia por inteiro as instruções do projeto (.claude/CLAUDE.md)');
      expect(copied).toContain('scripts/check_commit.py');
      window.localStorage.clear();
    });

    it('projeto sem harness oferece configurá-lo, com aprovação, e diz isso no pedido', async () => {
      const harness = {
        projectId: 'p-aaaaaaaaaaaa',
        state: 'absent',
        instructions: [],
        skills: [],
        agents: [],
        rules: [],
        gates: [],
        hooks: false,
        specCycle: false,
        managedBySpock: false
      };
      open([claude], { 'taskenv.harness': { harness } });
      const user = userEvent.setup();
      const guide = within(await screen.findByRole('region', { name: 'Onde estamos' }));
      await user.click(guide.getByRole('button', { name: 'Implementar com o agente' }));
      const card = within(await screen.findByTestId('agent-handoff'));

      expect(await card.findByText('Projeto sem harness')).toBeInTheDocument();
      expect(card.getByText(/você revisa e aprova antes de qualquer arquivo ser gravado/)).toBeInTheDocument();
      expect(card.getByRole('button', { name: 'Configurar o harness do projeto' })).toBeInTheDocument();

      await user.click(card.getByRole('button', { name: 'Copiar pedido ao agente' }));
      expect(await navigator.clipboard.readText()).toContain('não encontrou instruções para o agente');
      window.localStorage.clear();
    });

    it('projeto com harness só avisa que o pedido o torna obrigatório, sem oferecer configurar', async () => {
      const harness = {
        projectId: 'p-aaaaaaaaaaaa',
        state: 'configured',
        instructions: ['CLAUDE.md'],
        skills: ['a'],
        agents: [],
        rules: [],
        gates: [],
        hooks: false,
        specCycle: false,
        managedBySpock: false
      };
      open([claude], { 'taskenv.harness': { harness } });
      const user = userEvent.setup();
      const guide = within(await screen.findByRole('region', { name: 'Onde estamos' }));
      await user.click(guide.getByRole('button', { name: 'Implementar com o agente' }));
      const card = within(await screen.findByTestId('agent-handoff'));

      expect(await card.findByText('Harness do projeto achado')).toBeInTheDocument();
      expect(card.queryByRole('button', { name: 'Configurar o harness do projeto' })).not.toBeInTheDocument();
    });

    it('sem agente ligado ao projeto, a entrega oferece ligar um', async () => {
      open([]);
      const user = userEvent.setup();
      const guide = within(await screen.findByRole('region', { name: 'Onde estamos' }));
      await user.click(guide.getByRole('button', { name: 'Implementar com o agente' }));
      const card = within(await screen.findByTestId('agent-handoff'));
      expect(await card.findByRole('button', { name: 'Ligar o agente ao projeto' })).toBeInTheDocument();
      window.localStorage.clear();
    });

    it('conferir a entrega leva à Qualidade e a barra de retorno sabe voltar a esta execução', async () => {
      function Probe() {
        const location = useLocation();
        return <output data-testid="where">{`${location.pathname}|${JSON.stringify(location.state)}`}</output>;
      }
      window.localStorage.clear();
      render(
        <AppProviders>
          <MemoryRouter>
            <ExecutionPage
              runId="run-1"
              client={clientFor(done, undefined, {
                'aitool.list': { tools: [claude] },
                'management.taskdelivery': NOT_FOUND
              })}
            />
            <Probe />
          </MemoryRouter>
        </AppProviders>
      );
      const user = userEvent.setup();
      const guide = within(await screen.findByRole('region', { name: 'Onde estamos' }));
      await user.click(guide.getByRole('button', { name: 'Implementar com o agente' }));
      await user.click(
        within(await screen.findByTestId('agent-handoff')).getByRole('button', { name: 'Conferir a entrega' })
      );

      const where = screen.getByTestId('where').textContent ?? '';
      expect(where.startsWith('/qualidade|')).toBe(true);
      expect(where).toContain('/execucao/run-1');
      window.localStorage.clear();
    });

    it('uma execução já entregue abre direto no "falta conferir"', async () => {
      window.localStorage.clear();
      window.localStorage.setItem('spock.run-handoffs.v1', JSON.stringify(['run-1']));
      render(
        <AppProviders>
          <MemoryRouter>
            <ExecutionPage
              runId="run-1"
              client={clientFor(done, undefined, { 'management.taskdelivery': NOT_FOUND })}
            />
          </MemoryRouter>
        </AppProviders>
      );
      expect(
        await screen.findByRole('heading', { name: 'Entregue ao agente: falta conferir a entrega' })
      ).toBeInTheDocument();
      window.localStorage.clear();
    });

    it('o motor já registrou a entrega ao agente: a tela a trata como entregue mesmo sem a marca deste computador', async () => {
      const handoff = {
        id: 'a1',
        stepId: 'implementation',
        kind: 'agent_handoff',
        hash: 'a'.repeat(64),
        ref: 'ref',
        basis: 'declared',
        source: 'agent',
        facts: { agent: 'claude' },
        registeredAt: '2026-12-01T10:00:00Z',
        registeredBy: 'agent',
        superseded: false
      };
      open(
        [claude],
        { 'pipeline.task.sync': { ...syncFixture, task: { ...syncFixture.task, artifacts: [handoff] } } },
        false
      );

      expect(
        await screen.findByRole('heading', { name: 'Entregue ao agente: falta conferir a entrega' })
      ).toBeInTheDocument();
      expect(window.localStorage.getItem('spock.run-handoffs.v1')).toBeNull();
      window.localStorage.clear();
    });

    it('com a tarefa no ciclo, oferece abrir o ciclo completo dela; sem ela, não oferece', async () => {
      open([claude], { 'pipeline.task.sync': syncFixture }, true);

      const link = await screen.findByRole('link', { name: 'Ver o ciclo completo desta tarefa' });
      expect(link).toHaveAttribute('href', '/ciclo/APP-123');
      cleanup();

      open([claude], {}, true);
      await screen.findByRole('region', { name: 'Onde estamos' });
      expect(screen.queryByRole('link', { name: 'Ver o ciclo completo desta tarefa' })).not.toBeInTheDocument();
      window.localStorage.clear();
    });

    it('já entregue, procura o PR da tarefa pela branch e pela chave do Jira e mostra o que achou', async () => {
      const asked: unknown[] = [];
      open(
        [claude],
        {
          'management.taskdelivery': (params: unknown) => {
            asked.push(params);
            return delivery([pullRequest]);
          }
        },
        true
      );
      const guide = within(await screen.findByRole('region', { name: 'Onde estamos' }));
      expect(
        await screen.findByRole('heading', { name: 'PR #11 aberto: falta conferir e mesclar' })
      ).toBeInTheDocument();
      expect(asked[0]).toEqual({
        projectId: 'p-aaaaaaaaaaaa',
        key: 'APP-123',
        branch: 'spock/fix/APP-123-corrigir-o-timeout'
      });
      expect(guide.getByText('PR #11 aberto')).toBeInTheDocument();
      expect(guide.getByText('Checks passaram')).toBeInTheDocument();
      expect(guide.getByRole('button', { name: 'Abrir o PR' })).toBeInTheDocument();
      expect(guide.queryByRole('button', { name: 'Procurar o PR' })).not.toBeInTheDocument();
      window.localStorage.clear();
    });

    it('Ver o PR no Spock lê o pull request ao vivo, com a chave e a branch da tarefa, e fecha o painel', async () => {
      const asked: unknown[] = [];
      open(
        [claude],
        {
          'management.taskdelivery': delivery([pullRequest]),
          'management.pullrequest.detail': (params: unknown) => {
            asked.push(params);
            return pullRequestDetail;
          }
        },
        true
      );
      const guide = within(await screen.findByRole('region', { name: 'Onde estamos' }));
      expect(screen.queryByRole('region', { name: /Pull request #11 no Spock/ })).not.toBeInTheDocument();

      await userEvent.click(await guide.findByRole('button', { name: 'Ver o PR no Spock' }));

      const panel = within(await screen.findByRole('region', { name: /Pull request #11 no Spock/ }));
      expect(await panel.findByRole('heading', { name: 'Commits' })).toBeInTheDocument();
      expect(asked).toEqual([
        { projectId: 'p-aaaaaaaaaaaa', number: '11', key: 'APP-123', branch: 'spock/fix/APP-123-corrigir-o-timeout' }
      ]);

      await userEvent.click(panel.getByRole('button', { name: 'Fechar' }));
      expect(screen.queryByRole('region', { name: /Pull request #11 no Spock/ })).not.toBeInTheDocument();
      window.localStorage.clear();
    });

    describe('selo Comprovado na entrega', () => {
      const headCommit = 'abc12340123456789abcdef0123456789abcdef0';
      const approvedReview = {
        reviewId: 'rev-00000000000a',
        verdict: 'approved',
        headCommit,
        createdAt: '2026-12-10T11:00:00+00:00',
        matchesHead: true,
        deliveryDecision: null
      };
      const provenPullRequest = { ...pullRequest, headSha: 'abc1234', review: approvedReview };

      function openDelivered(pull: unknown) {
        open([claude], { 'management.taskdelivery': delivery([pull]) }, true);
      }

      it('com a revisão da ponta aprovada e as checagens passando, mostra Comprovado com os números e a ressalva', async () => {
        openDelivered(provenPullRequest);

        const seal = within(await screen.findByRole('region', { name: 'Comprovação da entrega' }));
        expect(seal.getByText('Comprovado: 2 de 2 checagens')).toBeInTheDocument();
        expect(seal.getByText(/Revisão de código da ponta abc1234: aprovada\./)).toBeInTheDocument();
        expect(seal.getByText(/Conforme a última sincronização/)).toBeInTheDocument();
        window.localStorage.clear();
      });

      it.each([
        ['o motor não achou revisão da ponta', { ...provenPullRequest, review: null }],
        ['a revisão é de outro commit', { ...provenPullRequest, review: { ...approvedReview, matchesHead: false } }],
        ['a revisão foi rejeitada', { ...provenPullRequest, review: { ...approvedReview, verdict: 'rejected' } }],
        [
          'a revisão foi inconclusiva',
          { ...provenPullRequest, review: { ...approvedReview, verdict: 'inconclusive' } }
        ],
        [
          'a pessoa recusou a entrega',
          { ...provenPullRequest, review: { ...approvedReview, deliveryDecision: 'rejected' } }
        ],
        ['as checagens não foram lidas', { ...provenPullRequest, checks: null }],
        [
          'há checagem rodando',
          {
            ...provenPullRequest,
            checks: { read: true, total: 2, passed: 1, failed: 0, running: 1, combinedStatus: null }
          }
        ],
        [
          'há checagem falhando',
          {
            ...provenPullRequest,
            checks: { read: true, total: 2, passed: 1, failed: 1, running: 0, combinedStatus: null }
          }
        ],
        [
          'não há checagem nenhuma',
          {
            ...provenPullRequest,
            checks: { read: true, total: 0, passed: 0, failed: 0, running: 0, combinedStatus: null }
          }
        ],
        ['o PR foi achado só pela chave', { ...provenPullRequest, matchedBy: 'key' }]
      ])('não mostra o selo quando %s', async (_name, pull) => {
        openDelivered(pull);

        const guide = within(await screen.findByRole('region', { name: 'Onde estamos' }));
        expect(await guide.findByRole('button', { name: 'Ver o PR no Spock' })).toBeInTheDocument();
        expect(screen.queryByRole('region', { name: 'Comprovação da entrega' })).not.toBeInTheDocument();
        expect(screen.queryByText(/Comprovado/)).not.toBeInTheDocument();
        window.localStorage.clear();
      });
    });

    describe('oferta de testes de interface depois do PR', () => {
      const OFFER = /O Pull Request #11 muda a interface\. Dá para validar com testes de interface \(Playwright\)/;
      const SUGGESTION = /O Pull Request #11 muda a interface\. O perfil Qualidade ajuda a testá-la/;
      const DETAIL = 'Implementação concluída. A alteração envolve fluxos de interface que precisam de validação';

      // O perfil é preferência da tela: grava-se depois de `open`, que limpa o armazenamento, e a tela relê pela escuta do armazenamento.
      function openWithProfiles(profiles: UsageProfileId[], pullRequests: unknown[]) {
        open(
          [claude],
          { 'management.taskdelivery': delivery(pullRequests), 'quality.handoff.prepare': handoffFixture },
          true
        );
        act(() => void saveUsageProfiles(profiles));
      }

      it('com o PR aberto e a Qualidade escolhida, oferece iniciar no lugar do cartão da passagem', async () => {
        openWithProfiles(['engineering', 'quality'], [pullRequest]);

        expect(await screen.findByRole('heading', { name: OFFER })).toBeInTheDocument();
        expect(screen.getByRole('button', { name: 'Iniciar testes de interface' })).toBeInTheDocument();
        expect(screen.queryByRole('heading', { name: DETAIL })).not.toBeInTheDocument();
        window.localStorage.clear();
      });

      it('com o PR aberto e sem a Qualidade, sugere o perfil em vez de oferecer iniciar', async () => {
        openWithProfiles(['engineering'], [pullRequest]);

        expect(await screen.findByRole('heading', { name: SUGGESTION })).toBeInTheDocument();
        expect(screen.queryByRole('button', { name: 'Iniciar testes de interface' })).not.toBeInTheDocument();
        window.localStorage.clear();
      });

      it('sem PR, segue o cartão da passagem para o QA e não oferece nada', async () => {
        openWithProfiles(['engineering', 'quality'], []);

        expect(await screen.findByRole('heading', { name: DETAIL })).toBeInTheDocument();
        expect(screen.queryByRole('heading', { name: OFFER })).not.toBeInTheDocument();
        expect(screen.queryByRole('heading', { name: SUGGESTION })).not.toBeInTheDocument();
        window.localStorage.clear();
      });
    });

    it('Procurar o PR sincroniza o GitHub do projeto e lê de novo', async () => {
      let synced = false;
      const issuesOnly = { ...syncedLink, id: 'int-2', scope: { ...syncedLink.scope, dataKinds: ['issues'] } };
      const syncs: unknown[] = [];
      open(
        [claude],
        {
          'management.taskdelivery': () => (synced ? delivery([pullRequest]) : NOT_FOUND),
          'integration.list': { integrations: [syncedLink, issuesOnly] },
          'integration.sync': (params: unknown) => {
            syncs.push(params);
            synced = true;
            return SYNCED;
          }
        },
        true
      );
      const user = userEvent.setup();
      const guide = within(await screen.findByRole('region', { name: 'Onde estamos' }));
      expect(await screen.findByText(/Nenhuma fonte com pull requests/)).toBeInTheDocument();
      await user.click(guide.getByRole('button', { name: 'Procurar o PR' }));

      expect(
        await screen.findByRole('heading', { name: 'PR #11 aberto: falta conferir e mesclar' })
      ).toBeInTheDocument();
      // A busca sincroniza a fonte que traz pull requests; com o PR achado, a das tarefas também (a lista do Início).
      await waitFor(() => expect(syncs).toContainEqual({ projectId: 'p-aaaaaaaaaaaa', integrationId: 'int-2' }));
      expect(syncs[0]).toEqual({ projectId: 'p-aaaaaaaaaaaa', integrationId: 'int-1' });
      window.localStorage.clear();
    });

    it('com o PR da tarefa já à vista, sincroniza as fontes de tarefas uma vez, sem esperar clique', async () => {
      const issuesOnly = { ...syncedLink, id: 'int-2', scope: { ...syncedLink.scope, dataKinds: ['issues'] } };
      const syncs: unknown[] = [];
      open(
        [claude],
        {
          'management.taskdelivery': delivery([pullRequest]),
          'integration.list': { integrations: [syncedLink, issuesOnly] },
          'integration.sync': (params: unknown) => {
            syncs.push(params);
            return SYNCED;
          }
        },
        true
      );
      await screen.findByRole('heading', { name: 'PR #11 aberto: falta conferir e mesclar' });

      // A fonte `int-1` traz tarefas e PRs; as duas entram, cada uma uma vez.
      await waitFor(() =>
        expect(syncs).toEqual([
          { projectId: 'p-aaaaaaaaaaaa', integrationId: 'int-1' },
          { projectId: 'p-aaaaaaaaaaaa', integrationId: 'int-2' }
        ])
      );
      window.localStorage.clear();
    });

    it('sem PR achado, a lista de tarefas não é sincronizada', async () => {
      const issuesOnly = { ...syncedLink, id: 'int-2', scope: { ...syncedLink.scope, dataKinds: ['issues'] } };
      const syncs: unknown[] = [];
      open(
        [claude],
        {
          'management.taskdelivery': NOT_FOUND,
          'integration.list': { integrations: [issuesOnly] },
          'integration.sync': (params: unknown) => {
            syncs.push(params);
            return SYNCED;
          }
        },
        true
      );
      expect(await screen.findByText(/Nenhuma fonte com pull requests/)).toBeInTheDocument();

      expect(syncs).toEqual([]);
      window.localStorage.clear();
    });

    it('se a busca falha, diz isso e deixa tentar de novo sem perder o que já se sabe', async () => {
      open(
        [claude],
        {
          'management.taskdelivery': () => {
            throw new Error('motor ocupado');
          }
        },
        true
      );
      expect(await screen.findByText(/Não consegui procurar o PR agora/)).toBeInTheDocument();
      expect(screen.getByRole('heading', { name: 'Entregue ao agente: falta conferir a entrega' })).toBeInTheDocument();
      window.localStorage.clear();
    });

    describe('ambiente isolado da tarefa', () => {
      const WORKTREE = 'C:/dados/tasks/app-123-corrigir-o-t-0a1b2c/worktree';
      const environment = (state: 'ready' | 'absent') => ({
        environment: {
          projectId: 'p-aaaaaaaaaaaa',
          branch: 'spock/fix/APP-123-corrigir-o-timeout',
          state,
          base: state === 'ready' ? 'main' : null,
          worktreePath: state === 'ready' ? WORKTREE : null,
          briefPath: state === 'ready' ? `${WORKTREE}/../pedido-ao-agente.md` : null,
          created: false,
          preparedAt: null
        }
      });

      it('o painel Ambiente da tarefa cria o ambiente e o passo de entrega passa a mostrá-lo; o pedido copiado manda trabalhar na pasta', async () => {
        const prepared: { brief: string }[] = [];
        let created = false;
        open([claude], {
          'repo.resolve': resolveFixture,
          'repo.prepare': (params: unknown) => {
            prepared.push(params as { brief: string });
            created = true;
            return readyFixture;
          },
          'taskenv.status': () => environment(created ? 'ready' : 'absent')
        });
        const { user, card } = await openHandoff();
        const preparation = within(await screen.findByTestId('repository-preparation'));

        expect(await card.findByText(/prepare o ambiente no painel Ambiente da tarefa/)).toBeInTheDocument();
        expect(card.queryByRole('button', { name: /Preparar ambiente|Criar ambiente/ })).not.toBeInTheDocument();
        await user.click(await preparation.findByRole('button', { name: 'Preparar o ambiente' }));
        await user.click(preparation.getByRole('button', { name: 'Criar ambiente' }));

        expect(await card.findByText('Ambiente pronto')).toBeInTheDocument();
        expect(card.getByText(WORKTREE)).toBeInTheDocument();
        // O motor só devolve o caminho depois de criar; por isso o pedido é gravado duas vezes, a segunda já com a pasta.
        expect(prepared).toHaveLength(2);
        expect(prepared[0]!.brief).toContain('TAREFA: APP-123');
        expect(prepared[0]!.brief).toContain('Crie a branch');
        expect(prepared[1]!.brief).toContain(readyFixture.outcome.workspace.workingDirectory);
        expect(prepared[1]!.brief).not.toContain('Crie a branch');

        await user.click(card.getByRole('button', { name: 'Copiar pedido ao agente' }));
        const copied = await navigator.clipboard.readText();
        expect(copied).toContain(WORKTREE);
        expect(copied).not.toContain('Crie a branch');
        window.localStorage.clear();
      });

      it('os cartões Ambiente da tarefa e Implementar com o agente leem o mesmo estado: ambiente que já existe não aparece como "ainda não preparado"', async () => {
        open([claude], { 'repo.resolve': resolveFixture, 'taskenv.status': environment('ready') });
        const { card } = await openHandoff();
        const preparation = within(await screen.findByTestId('repository-preparation'));

        expect(await card.findByText('Ambiente pronto')).toBeInTheDocument();
        expect(await preparation.findByText('Ambiente pronto')).toBeInTheDocument();
        expect(preparation.getByText(`Pronto em ${WORKTREE}`)).toBeInTheDocument();
        expect(preparation.queryByText('Ainda não preparado')).not.toBeInTheDocument();
        expect(preparation.queryByText('Pronto para preparar')).not.toBeInTheDocument();
        window.localStorage.clear();
      });

      it('sem ambiente, os dois cartões dizem que ele ainda não existe', async () => {
        open([claude], { 'repo.resolve': resolveFixture, 'taskenv.status': environment('absent') });
        const { card } = await openHandoff();
        const preparation = within(await screen.findByTestId('repository-preparation'));

        expect(await preparation.findByText('Ainda não preparado')).toBeInTheDocument();
        expect(card.queryByText('Ambiente pronto')).not.toBeInTheDocument();
        expect(card.getByText(/prepare o ambiente no painel Ambiente da tarefa/)).toBeInTheDocument();
        window.localStorage.clear();
      });

      it('o Criar PR de uma tarefa já entregue ao agente abre com a base do ambiente dela e a manda ao revisar', async () => {
        const prepares: Record<string, unknown>[] = [];
        open(
          [claude],
          {
            'taskenv.status': { environment: { ...environment('ready').environment, base: 'origin/develop' } },
            'management.pullrequest.prepare': (params: unknown) => {
              prepares.push(params as Record<string, unknown>);
              return {
                proposal: {
                  ...prepareCommentFixture.proposal,
                  action: 'create',
                  target: {
                    number: null,
                    url: null,
                    head: 'spock/fix/APP-123-corrigir-o-timeout',
                    base: 'develop',
                    title: null,
                    state: null
                  },
                  content: { title: 'APP-123', text: 'Corpo.', draft: false, mergeMethod: null }
                }
              };
            }
          },
          true
        );
        const user = userEvent.setup();

        await user.click(await screen.findByRole('button', { name: 'Criar PR' }));
        const dialog = await screen.findByRole('dialog', { name: 'Criar pull request no provedor' });

        expect(within(dialog).getByRole('textbox', { name: /Branch de destino/ })).toHaveValue('develop');
        await waitFor(() => expect(prepares).toHaveLength(1));
        expect(prepares[0]).toMatchObject({
          action: 'create',
          head: 'spock/fix/APP-123-corrigir-o-timeout',
          base: 'develop'
        });
        window.localStorage.clear();
      });

      it('ambiente que já existe aparece pronto sem a pessoa pedir de novo', async () => {
        open([claude], { 'taskenv.status': environment('ready') });
        const user = userEvent.setup();
        await user.click(
          within(await screen.findByRole('region', { name: 'Onde estamos' })).getByRole('button', {
            name: 'Implementar com o agente'
          })
        );
        const card = within(await screen.findByTestId('agent-handoff'));

        expect(await card.findByText('Ambiente pronto')).toBeInTheDocument();
        expect(card.queryByRole('button', { name: 'Preparar ambiente' })).not.toBeInTheDocument();
        window.localStorage.clear();
      });

      async function openHandoff() {
        const user = userEvent.setup();
        await user.click(
          within(await screen.findByRole('region', { name: 'Onde estamos' })).getByRole('button', {
            name: 'Implementar com o agente'
          })
        );
        return { user, card: within(await screen.findByTestId('agent-handoff')) };
      }

      it('abre o agente no terminal integrado só depois de a pessoa ver o que acontece e confirmar', async () => {
        const launch = vi.fn();
        open([claude], { 'taskenv.status': environment('ready') }, false, { launch });
        const { user, card } = await openHandoff();

        await user.click(await card.findByRole('button', { name: 'Abrir Claude Code no ambiente' }));
        expect(card.getByText(/no lugar do terminal atual/)).toBeInTheDocument();
        expect(card.getByText(/segue as permissões dele/)).toBeInTheDocument();
        await user.click(card.getByRole('button', { name: 'Cancelar' }));
        expect(launch).not.toHaveBeenCalled();

        await user.click(card.getByRole('button', { name: 'Abrir Claude Code no ambiente' }));
        await user.click(card.getByRole('button', { name: 'Abrir agora' }));

        // A tela manda a tarefa e o agente; a pasta quem descobre é o host, com o motor.
        expect(launch).toHaveBeenCalledExactlyOnceWith({
          projectId: 'p-aaaaaaaaaaaa',
          branch: 'spock/fix/APP-123-corrigir-o-timeout',
          agentId: 'claude-code'
        });
        // Abrir o agente com o pedido é levar a tarefa a ele: a execução passa a esperar a entrega.
        expect(JSON.parse(window.localStorage.getItem('spock.run-handoffs.v1') ?? '[]')).toContain('run-1');
        window.localStorage.clear();
      });

      it('não oferece abrir o agente sem ambiente pronto, fora do aplicativo ou para agente sem início interativo', async () => {
        const launch = vi.fn();
        open([claude], { 'taskenv.status': environment('absent') }, false, { launch });
        let handoff = await openHandoff();
        await handoff.card.findByText(/Pronto para usar: Claude Code/);
        expect(handoff.card.queryByRole('button', { name: /^Abrir .* no ambiente$/ })).not.toBeInTheDocument();
        cleanup();

        open([claude], { 'taskenv.status': environment('ready') });
        handoff = await openHandoff();
        await handoff.card.findByText('Ambiente pronto');
        expect(handoff.card.queryByRole('button', { name: /^Abrir .* no ambiente$/ })).not.toBeInTheDocument();
        cleanup();

        open([{ ...claude, id: 'gemini', name: 'Gemini CLI' }], { 'taskenv.status': environment('ready') }, false, {
          launch
        });
        handoff = await openHandoff();
        await handoff.card.findByText('Ambiente pronto');
        expect(handoff.card.queryByRole('button', { name: /^Abrir .* no ambiente$/ })).not.toBeInTheDocument();
        expect(launch).not.toHaveBeenCalled();
        window.localStorage.clear();
      });

      it('se o motor recusa, o cartão diz o motivo e deixa tentar de novo, sem mudar o passo de entrega', async () => {
        open([claude], {
          'repo.resolve': resolveFixture,
          'repo.prepare': () => {
            throw new Error('recusado');
          },
          'taskenv.status': environment('absent')
        });
        const { user, card } = await openHandoff();
        const preparation = within(await screen.findByTestId('repository-preparation'));
        await user.click(await preparation.findByRole('button', { name: 'Preparar o ambiente' }));
        await user.click(preparation.getByRole('button', { name: 'Criar ambiente' }));

        expect(await preparation.findByRole('alert')).toHaveTextContent('Não foi possível preparar o ambiente.');
        expect(preparation.getByRole('button', { name: 'Tentar de novo' })).toBeInTheDocument();
        expect(card.queryByText('Ambiente pronto')).not.toBeInTheDocument();
        window.localStorage.clear();
      });
    });
  });

  it('com o resultado, a evidência traz a origem conferida e o risco do impacto tem texto próprio', async () => {
    const finished = clientFor({
      ...done,
      events: [],
      result: {
        ...done.result!,
        evidence: [
          {
            filePath: 'docs/nota.md',
            excerpt: 'trecho visível',
            chunkId: 'docs/nota.md#1',
            hash: 'b'.repeat(64),
            score: 1.25
          }
        ],
        impact: {
          schema: 'engineering.impact.v1',
          areas: ['servico'],
          risks: ['sem-stack'],
          evidence: ['docs/nota.md#1']
        }
      }
    });
    const { container } = render(
      <AppProviders>
        <MemoryRouter>
          <ExecutionPage runId="run-1" client={finished} />
        </MemoryRouter>
      </AppProviders>
    );

    expect(await screen.findByText('Nenhuma stack foi identificada no projeto.')).toBeInTheDocument();
    expect(screen.getByText('docs/nota.md').closest('li')).toHaveTextContent(
      'Trecho docs/nota.md#1 · versão bbbbbbbbbbbb · citado no impacto técnico'
    );
    await expectNoA11yViolations(container);
  });

  describe('dependências do impacto', () => {
    const recorded = {
      schema: 'engineering.impact.graph.v1' as const,
      source: 'index' as const,
      indexComplete: true,
      readAt: '2026-11-02T19:00:00.000+00:00',
      files: [
        {
          file: 'docs/nota.md',
          state: 'read' as const,
          indexedAt: '2026-11-02T18:59:00.000+00:00',
          dependents: { total: 1, cut: false, items: [{ file: 'tests/NotaTests.cs', kind: 'tests' as const }] },
          dependencies: { total: 0, items: [] }
        }
      ]
    };
    const show = (result: WorkflowSnapshot['result']) =>
      render(
        <AppProviders>
          <MemoryRouter>
            <ExecutionPage runId="run-1" client={clientFor({ ...done, events: [], result })} />
          </MemoryRouter>
        </AppProviders>
      );

    it('com o grafo gravado mostra o que valia na execução e deixa o mapa de agora à parte', async () => {
      show({ ...done.result!, dependencyGraph: recorded });

      const list = await screen.findByRole('list', { name: 'Dependências gravadas na execução' });
      expect(within(list).getByText('tests/NotaTests.cs')).toBeInTheDocument();
      expect(screen.getByRole('button', { name: 'Ver também o mapa de agora' })).toBeInTheDocument();
      expect(screen.queryByText(/feita antes de o motor gravar/)).not.toBeInTheDocument();
    });

    it('sem o grafo, a execução antiga diz que as dependências não foram gravadas e o botão lê o mapa de agora', async () => {
      show(done.result);

      expect(await screen.findByText(/feita antes de o motor gravar as dependências/)).toBeInTheDocument();
      expect(screen.getByRole('button', { name: 'Ver as dependências dos arquivos citados' })).toBeInTheDocument();
    });

    it('depois de reiniciar o app o retrato volta sem impacto, e o grafo gravado ainda aparece', async () => {
      show({ ...done.result!, impact: undefined, dependencyGraph: recorded });

      expect(await screen.findByRole('list', { name: 'Dependências gravadas na execução' })).toBeInTheDocument();
      expect(screen.getByRole('heading', { name: 'Impacto técnico' })).toBeInTheDocument();
    });
  });

  it('a âncora interna do índice não aparece na tela da execução', async () => {
    const finished = clientFor({
      ...done,
      events: [],
      result: {
        ...done.result!,
        evidence: [
          {
            filePath: 'docs/arquitetura.md',
            excerpt: 'as camadas apontam para dentro',
            chunkId: 'docs/arquitetura.md#h:6.5-camadas'
          }
        ]
      }
    });
    render(
      <AppProviders>
        <MemoryRouter>
          <ExecutionPage runId="run-1" client={finished} />
        </MemoryRouter>
      </AppProviders>
    );

    const row = (await screen.findByText('docs/arquitetura.md')).closest('li')!;
    expect(row).toHaveTextContent('Trecho da seção 6.5 camadas');
    expect(row).not.toHaveTextContent('#h:');
  });

  it('a tela completa (etapas, avaliação, ações e uso) passa no axe', async () => {
    const full = clientFor({
      ...proposing,
      events: [
        ...proposing.events,
        { seq: 3, type: 'eval.completed', data: { evalId: 'EV-JUDGE-001', kind: 'model', outcome: 'passed' } }
      ],
      result: null
    });
    const { container } = render(
      <AppProviders>
        <MemoryRouter>
          <ExecutionPage runId="run-1" client={full} />
        </MemoryRouter>
      </AppProviders>
    );

    expect(await screen.findByRole('checkbox', { name: /Registrar a decisão de arquitetura/ })).toBeInTheDocument();
    expect(screen.getByText(/^Etapas \(/)).toBeInTheDocument();
    expect(
      within(screen.getByRole('list', { name: /^Etapas \(/ }))
        .getByText('Aprovação')
        .closest('li')
    ).toHaveTextContent('Esperando a sua decisão');
    await expectNoA11yViolations(container);
  });

  it('o Planejamento aparece com o nome certo na linha do tempo', async () => {
    const client = clientFor({
      ...done,
      events: [
        { seq: 0, type: 'agent.started', data: { agentId: 'planning' } },
        { seq: 1, type: 'agent.completed', data: { agentId: 'planning' } }
      ]
    });
    render(
      <AppProviders>
        <MemoryRouter>
          <ExecutionPage runId="run-1" client={client} />
        </MemoryRouter>
      </AppProviders>
    );

    expect(await screen.findByText('Planejamento começou')).toBeInTheDocument();
    expect(screen.getByText('Planejamento concluiu')).toBeInTheDocument();
  });
});

describe('Execução · abas', () => {
  const renderPage = (snapshot: WorkflowSnapshot) =>
    render(
      <AppProviders>
        <MemoryRouter>
          <ExecutionPage runId="run-1" client={clientFor(snapshot)} />
        </MemoryRouter>
      </AppProviders>
    );

  it('abre no Resumo e guarda evidências, avaliação e detalhes técnicos nas outras abas', async () => {
    renderPage(done);

    const tablist = await screen.findByRole('tablist', { name: 'Seções da execução' });
    const tabs = within(tablist).getAllByRole('tab');
    expect(tabs.map((tab) => tab.textContent)).toEqual(['Resumo', 'Evidências e avaliação1', 'Detalhes técnicos']);
    expect(screen.getByRole('tab', { name: 'Resumo' })).toHaveAttribute('aria-selected', 'true');
    expect(screen.getByText('1 etapa(s). Stacks detectadas: 1. Trechos: 1.')).toBeVisible();
    expect(screen.getByText('docs/nota.md')).not.toBeVisible();

    await userEvent.click(screen.getByRole('tab', { name: /^Evidências e avaliação/ }));
    expect(screen.getByText('docs/nota.md')).toBeVisible();
    expect(screen.getByRole('heading', { name: 'Como isto foi verificado' })).toBeVisible();
    expect(screen.getByText('1 etapa(s). Stacks detectadas: 1. Trechos: 1.')).not.toBeVisible();

    await userEvent.click(screen.getByRole('tab', { name: 'Detalhes técnicos' }));
    expect(screen.getByRole('list', { name: 'O que aconteceu' })).toBeVisible();
    expect(screen.getByText('docs/nota.md')).not.toBeVisible();
  });

  it('o painel de cima traz de volta ao Resumo quem está em outra aba', async () => {
    renderPage(done);

    await userEvent.click(await screen.findByRole('tab', { name: 'Detalhes técnicos' }));
    expect(screen.getByRole('tab', { name: 'Resumo' })).toHaveAttribute('aria-selected', 'false');

    await userEvent.click(screen.getByRole('button', { name: 'Ver o resultado' }));

    expect(screen.getByRole('tab', { name: 'Resumo' })).toHaveAttribute('aria-selected', 'true');
    expect(screen.getByText('1 etapa(s). Stacks detectadas: 1. Trechos: 1.')).toBeVisible();
    // O destino do botão só existe à vista depois da troca de aba: o foco precisa chegar nele.
    expect(document.getElementById('resultado')).toHaveFocus();
  });

  it('uma limitação que afeta o resultado é avisada no Resumo e leva à aba das evidências', async () => {
    renderPage({
      ...done,
      result: {
        ...done.result!,
        limitations: [{ code: 'MODEL_UNAVAILABLE', message: 'O modelo configurado não respondeu.' }]
      }
    });

    expect(await screen.findByText(/1 limitação afeta o resultado\./)).toBeVisible();
    await userEvent.click(screen.getByRole('button', { name: 'Ver em Evidências e avaliação' }));

    expect(screen.getByRole('tab', { name: /^Evidências e avaliação/ })).toHaveAttribute('aria-selected', 'true');
    expect(screen.getByText('O modelo configurado não respondeu.')).toBeVisible();
  });

  it('sem nada além do resumo não desenha abas', async () => {
    renderPage({ ...paused, state: 'running', events: [], result: null });

    expect(await screen.findByRole('region', { name: 'Onde estamos' })).toBeInTheDocument();
    expect(screen.queryByRole('tablist')).not.toBeInTheDocument();
  });

  it('as abas passam no axe', async () => {
    const { container } = renderPage(done);

    await screen.findByRole('tablist', { name: 'Seções da execução' });
    await expectNoA11yViolations(container);
  });
});

describe('Execução · desfazer o que a ação gravou', () => {
  const wrote: WorkflowSnapshot = {
    ...done,
    result: {
      ...done.result!,
      actions: [
        {
          id: 'act-decisao-impacto',
          kind: 'file.write',
          summary: 'Registrar a decisão de arquitetura',
          target: '.mariliz/decisions/ex-0123456789ab-impacto.md',
          status: 'executed'
        }
      ]
    }
  };

  /** O diário diz se dá para desfazer; depois de desfazer, diz de novo (reverted ou não). */
  function undoClient(snapshot: WorkflowSnapshot, before: { canRevert: boolean; reverted: boolean }, after = before) {
    const calls: { method: string; params: Record<string, unknown> }[] = [];
    let reverts = 0;
    const client: EngineClient = {
      async request(method, params, schema) {
        calls.push({ method, params });
        if (method === 'run.snapshot') {
          return schema.parse(
            params.runId === 'run-revert' ? { ...done, runId: 'run-revert', state: 'completed' } : snapshot
          );
        }
        if (method === 'run.detail') return schema.parse({ ...runDetailFixture, ...(reverts > 0 ? after : before) });
        if (method === 'harness.revert') {
          reverts += 1;
          return schema.parse({ runId: 'run-revert' });
        }
        throw new Error(method);
      },
      async onEvent() {
        return () => undefined;
      }
    };
    return { client, calls };
  }

  const renderWith = (client: EngineClient) =>
    render(
      <AppProviders>
        <MemoryRouter>
          <ExecutionPage runId="run-1" client={client} />
        </MemoryRouter>
      </AppProviders>
    );

  it('com o arquivo gravado, confirma antes e desfaz pelo mesmo caminho do Harness', async () => {
    const { client, calls } = undoClient(
      wrote,
      { canRevert: true, reverted: false },
      { canRevert: false, reverted: true }
    );
    const { container } = renderWith(client);

    await userEvent.click(await screen.findByRole('button', { name: 'Desfazer o que a ação gravou' }));
    expect(calls.some((call) => call.method === 'harness.revert')).toBe(false);
    await expectNoA11yViolations(container);
    await userEvent.click(screen.getByRole('button', { name: 'Desfazer' }));

    expect(await screen.findByText('O arquivo que a ação aprovada gravou saiu do projeto.')).toBeInTheDocument();
    expect(calls.find((call) => call.method === 'harness.revert')?.params).toEqual({
      projectId: 'p-aaaaaaaaaaaa',
      runId: 'run-1'
    });
    expect(calls.find((call) => call.method === 'run.detail')?.params).toEqual({
      projectId: 'p-aaaaaaaaaaaa',
      runId: 'run-1'
    });
  });

  it('se um arquivo mudou depois da ação, diz que ficou e onde ver', async () => {
    const { client } = undoClient(wrote, { canRevert: true, reverted: false });
    renderWith(client);

    await userEvent.click(await screen.findByRole('button', { name: 'Desfazer o que a ação gravou' }));
    await userEvent.click(screen.getByRole('button', { name: 'Desfazer' }));

    expect(await screen.findByText('Nem tudo foi desfeito')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Execuções' })).toBeInTheDocument();
  });

  it('já desfeita, diz isso em vez de oferecer de novo', async () => {
    const { client } = undoClient(wrote, { canRevert: false, reverted: true });
    renderWith(client);

    expect(await screen.findByText('O arquivo que a ação aprovada gravou saiu do projeto.')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Desfazer o que a ação gravou' })).not.toBeInTheDocument();
  });

  it('sem ação executada, nem pergunta ao diário', async () => {
    const { client, calls } = undoClient(done, { canRevert: true, reverted: false });
    renderWith(client);

    expect(await screen.findByText('1 etapa(s). Stacks detectadas: 1. Trechos: 1.')).toBeInTheDocument();
    expect(calls.some((call) => call.method === 'run.detail')).toBe(false);
    expect(screen.queryByRole('button', { name: 'Desfazer o que a ação gravou' })).not.toBeInTheDocument();
  });
});
