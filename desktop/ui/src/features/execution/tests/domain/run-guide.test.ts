import { describe, expect, it } from 'vitest';

import type {
  AgentActivity,
  ProjectTaskDelivery,
  TaskPullRequest,
  TimelineEvent,
  WorkflowSnapshot
} from '@/shared/schema';

import { deriveGuide, type GuideInput } from '../../domain/run-guide';

type Result = WorkflowSnapshot['result'];

const pr = (over: Partial<TaskPullRequest> = {}): TaskPullRequest => ({
  source: 'github',
  number: '11',
  title: 'APP-123 Corrigir timeout',
  state: 'open',
  url: 'https://example.test/pull/11',
  headBranch: 'spock/app-123-corrigir-timeout',
  baseBranch: 'master',
  updatedAt: '2026-12-10T12:00:00+00:00',
  matchedBy: 'branch',
  mergeableState: 'clean',
  changedFiles: 3,
  checks: null,
  reviews: { approved: 1, changesRequested: 0, pending: 0 },
  ...over
});

const deliveryOf = (pullRequests: TaskPullRequest[], limitations: string[] = []): ProjectTaskDelivery => ({
  projectId: 'p-1',
  generatedAt: '2026-12-10T12:00:00+00:00',
  complete: true,
  hasPullRequestSource: true,
  pullRequests,
  limitations
});

const ev = (seq: number, type: string, data: Record<string, unknown> = {}): TimelineEvent => ({ seq, type, data });
const started = (agentId: string) => ev(0, 'agent.started', { agentId });
const completed = (agentId: string) => ev(0, 'agent.completed', { agentId });

const base = (over: Partial<GuideInput> = {}): GuideInput => ({
  events: [],
  state: 'running',
  result: null,
  request: null,
  pendingActions: 0,
  ...over
});

const result = (over: Partial<NonNullable<Result>> = {}): NonNullable<Result> => ({
  kind: 'workflow',
  summary: '3 etapa(s).',
  evidence: [],
  limitations: [],
  ...over
});

const states = (guide: ReturnType<typeof deriveGuide>) => Object.fromEntries(guide.journey.map((s) => [s.id, s.state]));

describe('deriveGuide · enquanto roda', () => {
  it('sem eventos, diz que está lendo o projeto e que nada foi alterado', () => {
    const guide = deriveGuide(base());
    expect(guide.live).toBe('working');
    expect(guide.headline).toBe('O Spock está lendo o seu projeto');
    expect(states(guide)).toMatchObject({ request: 'done', context: 'current', result: 'upcoming' });
    expect(guide.changes).toMatch(/só lê o projeto/);
  });

  it('acompanha a etapa do plano e a do impacto', () => {
    const planning = deriveGuide(base({ events: [ev(1, 'context.retrieved'), started('planning')] }));
    expect(planning.headline).toBe('O Spock está montando o plano');
    expect(states(planning)).toMatchObject({ context: 'done', plan: 'current' });

    const impact = deriveGuide(base({ events: [started('planning'), completed('planning'), started('architecture')] }));
    expect(impact.headline).toBe('O Spock está avaliando o impacto técnico');
    expect(states(impact)).toMatchObject({ plan: 'done', impact: 'current' });
  });

  it('nunca inventa o plano como etapa em curso quando o motor não emitiu agente de plano', () => {
    const guide = deriveGuide(base({ events: [ev(1, 'context.retrieved'), started('architecture')] }));
    expect(states(guide)).toMatchObject({ context: 'done', plan: 'done', impact: 'current' });
  });

  it('não promete a etapa de aprovação sem que ela exista nem tenha sido pedida', () => {
    expect(deriveGuide(base()).journey.map((s) => s.id)).not.toContain('approval');
    const asked = deriveGuide(base({ request: { goal: 'x', impact: true, requiresApproval: true, useModel: false } }));
    expect(asked.journey.map((s) => s.id)).toContain('approval');
  });

  it('tira o impacto da trilha quando a pessoa não pediu', () => {
    const guide = deriveGuide(
      base({ request: { goal: 'x', impact: false, requiresApproval: false, useModel: false } })
    );
    expect(guide.journey.map((s) => s.id)).not.toContain('impact');
  });
});

describe('deriveGuide · aprovação', () => {
  const awaiting = base({
    state: 'awaiting_approval',
    events: [
      started('architecture'),
      completed('architecture'),
      ev(5, 'approval.required', { approvalId: 'a', actions: [] })
    ]
  });

  it('sem ação proposta, diz que aprovar só libera a conclusão', () => {
    const guide = deriveGuide(awaiting);
    expect(guide.live).toBe('waiting');
    expect(guide.headline).toBe('Aguardando a sua aprovação');
    expect(guide.detail).toMatch(/Não há ação proposta/);
    expect(guide.next).toBe('Clique em Aprovar para concluir a execução.');
    expect(states(guide)).toMatchObject({ impact: 'done', approval: 'current', result: 'upcoming' });
  });

  it('com ações, conta quantas e diz que o que ficar sem marca não roda', () => {
    const guide = deriveGuide({ ...awaiting, pendingActions: 2 });
    expect(guide.detail).toMatch(/2 ações/);
    expect(guide.next).toMatch(/sem marca não é executado/);
  });

  it('depois da aprovação o resultado é o que está em curso', () => {
    const guide = deriveGuide(
      base({ events: [started('architecture'), completed('architecture'), ev(5, 'approval.required')] })
    );
    expect(states(guide)).toMatchObject({ approval: 'done', result: 'current' });
  });
});

describe('deriveGuide · terminou', () => {
  it('"com limitações" só informativo é dito como aviso, não como falha', () => {
    const guide = deriveGuide(
      base({
        state: 'completed_with_limitations',
        events: [started('architecture'), completed('architecture')],
        result: result({
          impact: { schema: 'engineering.impact.v1', areas: ['servico'], risks: [], evidence: [] },
          limitations: [
            { code: 'EMBEDDINGS_NOT_READY', message: 'A busca é híbrida.' },
            { code: 'JUDGE_NOT_RUN', message: 'O juiz por modelo não é o veredito desta fase.' }
          ]
        })
      })
    );
    expect(guide.tone).toBe('success');
    expect(guide.live).toBeNull();
    expect(guide.headline).toBe('Análise concluída');
    expect(guide.detail).toMatch(/não uma falha/);
    expect(states(guide).result).toBe('done');
    expect(guide.changes).toBe('Nada foi alterado no seu projeto.');
    expect(guide.next).toMatch(/não desenvolve a tarefa/);
  });

  it('limitação que enfraquece a análise vira alerta com a mensagem do motor', () => {
    const guide = deriveGuide(
      base({
        state: 'completed_with_limitations',
        events: [started('architecture'), completed('architecture')],
        result: result({
          limitations: [{ code: 'RAG_NO_HITS', message: 'Nenhum trecho do projeto corresponde ao pedido.' }]
        })
      })
    );
    expect(guide.tone).toBe('warning');
    expect(guide.detail).toBe('Nenhum trecho do projeto corresponde ao pedido.');
    expect(states(guide).result).toBe('attention');
  });

  it('falha marca onde parou e o que ficou sem rodar, com o motivo do motor', () => {
    const guide = deriveGuide(
      base({
        state: 'failed',
        events: [ev(1, 'context.retrieved'), started('planning')],
        result: result({ error: { code: 'AI_RUNTIME_TIMEOUT', message: 'Passou do tempo.' } })
      })
    );
    expect(guide.tone).toBe('danger');
    expect(guide.detail).toBe('Passou do tempo.');
    expect(states(guide)).toMatchObject({ context: 'done', plan: 'failed', result: 'failed' });
  });

  it('cancelada não vira falha', () => {
    const guide = deriveGuide(base({ state: 'cancelled', events: [ev(1, 'context.retrieved')] }));
    expect(guide.tone).toBe('info');
    expect(states(guide)).toMatchObject({ context: 'skipped', result: 'skipped' });
  });

  it('conta as ações executadas e distingue o que não foi gravado', () => {
    const action = (status: string) => ({ id: status, kind: 'file.write', summary: 'Gravar', status });
    const executed = deriveGuide(base({ state: 'completed', result: result({ actions: [action('executed')] }) }));
    expect(executed.changes).toBe('1 ação executada; veja Ações abaixo.');
    const skipped = deriveGuide(base({ state: 'completed', result: result({ actions: [action('skipped')] }) }));
    expect(skipped.changes).toBe('Nada foi gravado: as ações propostas não foram executadas.');
  });
});

describe('deriveGuide · o pedido e o que foi feito', () => {
  const asked = { goal: 'Adicionar timeout', impact: true, requiresApproval: false, useModel: true };
  const finished = base({ state: 'completed', events: [started('architecture'), completed('architecture')] });

  it('avisa quando pediu o modelo e a execução não o usou', () => {
    const guide = deriveGuide({
      ...finished,
      request: asked,
      result: result({ impact: { schema: 'engineering.impact.v1', areas: ['projeto'], risks: [], evidence: [] } })
    });
    expect(guide.checks).toEqual([
      expect.objectContaining({ id: 'model', state: 'warning' }),
      expect.objectContaining({ id: 'impact', state: 'ok' })
    ]);
  });

  it('confirma o modelo quando ele rodou', () => {
    const guide = deriveGuide({
      ...finished,
      request: asked,
      result: result({ usage: { modelCalls: 2, inputTokens: 10, outputTokens: 5 } })
    });
    expect(guide.checks.find((c) => c.id === 'model')).toMatchObject({ state: 'ok' });
    expect(guide.checks.find((c) => c.id === 'impact')).toMatchObject({ state: 'warning' });
  });

  it('sem modelo, diz como pedir uma análise com modelo', () => {
    const guide = deriveGuide({ ...finished, request: { ...asked, useModel: false } });
    expect(guide.checks[0]?.text).toMatch(/marque “Usar modelo”/);
  });

  it('avisa quando exigiu aprovação e a execução terminou sem pausar', () => {
    const guide = deriveGuide({ ...finished, request: { ...asked, useModel: false, requiresApproval: true } });
    expect(guide.checks.find((c) => c.id === 'approval')).toMatchObject({ state: 'warning' });
  });

  it('sem o pedido lembrado, ainda diz que rodou sem modelo e não compara nada', () => {
    const guide = deriveGuide(finished);
    expect(guide.checks).toEqual([expect.objectContaining({ id: 'model', state: 'info' })]);
  });

  it('enquanto roda, não cobra o que ainda não aconteceu', () => {
    const guide = deriveGuide(base({ request: asked }));
    expect(guide.checks).toEqual([]);
  });
});

describe('deriveGuide · ações e resultado de relance', () => {
  const finished = (over: Partial<GuideInput> = {}) =>
    base({
      state: 'completed_with_limitations',
      events: [started('architecture'), completed('architecture')],
      result: result({
        evidence: [{ filePath: 'a.md', excerpt: 'x', chunkId: 'a.md#1' }],
        impact: { schema: 'engineering.impact.v1', areas: ['servico'], risks: [], evidence: [] }
      }),
      ...over
    });

  it('enquanto roda não oferece nada; esperando aprovação, leva até ela', () => {
    expect(deriveGuide(base()).actions).toEqual([]);
    expect(deriveGuide(base({ state: 'awaiting_approval' })).actions).toEqual(['jump-approval']);
  });

  it('sem modelo e com modelo configurado, oferece refazer com ele; sem configurar, oferece configurar', () => {
    expect(deriveGuide(finished({ modelConfigured: true })).actions).toEqual([
      'implement',
      'see-result',
      'retry-with-model',
      'new-request'
    ]);
    expect(deriveGuide(finished({ modelConfigured: false })).actions).toEqual([
      'implement',
      'see-result',
      'configure-model',
      'new-request'
    ]);
  });

  it('não adivinha enquanto o motor não disse se há modelo', () => {
    expect(deriveGuide(finished({ modelConfigured: null })).actions).toEqual([
      'implement',
      'see-result',
      'new-request'
    ]);
  });

  it('com modelo já usado não oferece configurar nem refazer', () => {
    const used = finished({
      modelConfigured: true,
      result: result({
        usage: { modelCalls: 1, inputTokens: 1, outputTokens: 1 },
        impact: { schema: 'engineering.impact.v1', areas: ['servico'], risks: [], evidence: [] }
      })
    });
    expect(deriveGuide(used).actions).toEqual(['implement', 'see-result', 'new-request']);
  });

  it('falha e cancelamento oferecem tentar de novo', () => {
    expect(deriveGuide(base({ state: 'failed' })).actions).toEqual(['retry', 'new-request']);
    expect(deriveGuide(base({ state: 'cancelled' })).actions).toEqual(['retry', 'new-request']);
  });

  it('resume o resultado em chips curtos', () => {
    expect(deriveGuide(finished()).chips).toEqual([
      { id: 'model', label: 'Sem modelo', tone: 'neutral' },
      { id: 'changes', label: 'Nada alterado', tone: 'neutral' },
      { id: 'evidence', label: '1 trecho', tone: 'neutral' }
    ]);
    expect(deriveGuide(base()).chips).toEqual([]);
  });
});

describe('deriveGuide · da análise ao PR', () => {
  const finished = (over: Partial<GuideInput> = {}) =>
    base({
      state: 'completed_with_limitations',
      events: [started('architecture'), completed('architecture')],
      result: result({
        impact: { schema: 'engineering.impact.v1', areas: ['servico'], risks: [], evidence: [] }
      }),
      ...over
    });

  it('mostra desde o começo o caminho depois da análise, para a pessoa ver o que vem', () => {
    const ids = (guide: ReturnType<typeof deriveGuide>) => guide.journey.map((step) => step.id);
    expect(ids(deriveGuide(base()))).toEqual([
      'request',
      'context',
      'plan',
      'impact',
      'result',
      'implement',
      'deliver'
    ]);
    expect(states(deriveGuide(base()))).toMatchObject({ implement: 'upcoming', deliver: 'upcoming' });
  });

  it('terminada a análise, o passo seguinte é implementar e a ação principal leva a ele', () => {
    const guide = deriveGuide(finished());
    expect(states(guide)).toMatchObject({ result: 'done', implement: 'upcoming', deliver: 'upcoming' });
    expect(guide.actions[0]).toBe('implement');
    expect(guide.next).toMatch(/Implementar com o agente/);
  });

  it('depois de entregue ao agente, falta achar o PR: a ação principal passa a ser procurá-lo', () => {
    const guide = deriveGuide(finished({ handedOff: true }));
    expect(guide.headline).toBe('Entregue ao agente: falta conferir a entrega');
    expect(states(guide)).toMatchObject({ result: 'done', implement: 'current', deliver: 'upcoming' });
    expect(guide.actions.slice(0, 3)).toEqual(['find-pr', 'check-delivery', 'show-handoff']);
    expect(guide.actions).not.toContain('implement');
    expect(guide.chips).toContainEqual({ id: 'handoff', label: 'Entregue ao agente', tone: 'success' });
  });

  it('com a Implementação concluída no ciclo, a tela para de oferecer implementar e diz que o agente implementou', () => {
    const guide = deriveGuide(finished({ implemented: true }));
    expect(guide.headline).toBe('Implementada pelo agente: falta conferir a entrega');
    expect(guide.detail).toMatch(/O Spock não escreve o código/);
    expect(states(guide)).toMatchObject({ result: 'done', implement: 'done', deliver: 'current' });
    expect(guide.actions.slice(0, 3)).toEqual(['find-pr', 'check-delivery', 'show-handoff']);
    expect(guide.actions).not.toContain('implement');
    expect(guide.next).not.toMatch(/Implementar com o agente/);
    expect(guide.chips).toContainEqual({ id: 'handoff', label: 'Implementada pelo agente', tone: 'success' });
    expect(guide.chips.map((chip) => chip.id)).not.toContain('changes');
  });

  it('a Implementação do ciclo só vale numa análise que terminou', () => {
    const guide = deriveGuide(base({ state: 'failed', implemented: true }));
    expect(guide.actions).toEqual(['retry', 'new-request']);
    expect(guide.headline).not.toMatch(/Implementada/);
  });

  it('procurou e não achou: o motivo vem da busca, sem inventar PR', () => {
    const guide = deriveGuide(
      finished({
        handedOff: true,
        delivery: deliveryOf([], ['Nenhuma fonte com pull requests está ligada a este projeto.'])
      })
    );
    expect(guide.detail).toMatch(/ainda não achou o PR/);
    expect(guide.detail).toMatch(/Nenhuma fonte com pull requests/);
    expect(states(guide)).toMatchObject({ implement: 'current', deliver: 'upcoming' });
    expect(guide.actions[0]).toBe('find-pr');
  });

  describe('com o PR achado', () => {
    const open = deriveGuide(
      finished({
        handedOff: true,
        delivery: deliveryOf([
          pr({ checks: { read: true, total: 3, passed: 2, failed: 0, running: 1, combinedStatus: null } })
        ])
      })
    );

    it('fecha a implementação e põe a entrega em andamento', () => {
      expect(states(open)).toMatchObject({ result: 'done', implement: 'done', deliver: 'current' });
      expect(open.headline).toBe('PR #11 aberto: falta conferir e mesclar');
      expect(open.actions.slice(0, 3)).toEqual(['check-delivery', 'open-pr', 'see-pr']);
    });

    it('resume estado, checks e revisões em chips, e não repete "Entregue ao agente"', () => {
      expect(open.chips).toEqual(
        expect.arrayContaining([
          { id: 'pr', label: 'PR #11 aberto', tone: 'neutral' },
          { id: 'checks', label: '1 check rodando', tone: 'neutral' },
          { id: 'reviews', label: '1 aprovação', tone: 'success' }
        ])
      );
      expect(open.chips.map((chip) => chip.id)).not.toContain('handoff');
    });

    it('vale como entrega mesmo sem o aviso de que o pedido foi copiado por aqui', () => {
      const guide = deriveGuide(finished({ delivery: deliveryOf([pr()]) }));
      expect(states(guide)).toMatchObject({ implement: 'done', deliver: 'current' });
    });

    it('check que falhou ou revisão que pede mudança chamam atenção', () => {
      const guide = deriveGuide(
        finished({
          delivery: deliveryOf([
            pr({
              checks: { read: true, total: 2, passed: 1, failed: 1, running: 0, combinedStatus: null },
              reviews: { approved: 0, changesRequested: 1, pending: 0 }
            })
          ])
        })
      );
      expect(guide.chips).toEqual(
        expect.arrayContaining([
          { id: 'checks', label: '1 check falhou', tone: 'warning' },
          { id: 'reviews', label: 'Mudanças pedidas', tone: 'warning' }
        ])
      );
    });

    it('sem checks lidos, não afirma que passaram', () => {
      const guide = deriveGuide(finished({ delivery: deliveryOf([pr({ checks: null, reviews: null })]) }));
      expect(guide.chips.map((chip) => chip.id)).toEqual(['model', 'pr', 'changes']);
    });

    it('rascunho diz que o agente ainda não terminou', () => {
      const guide = deriveGuide(finished({ delivery: deliveryOf([pr({ state: 'draft' })]) }));
      expect(guide.headline).toMatch(/rascunho/);
      expect(states(guide)).toMatchObject({ deliver: 'current' });
    });

    it('mesclado conclui a trilha e só oferece abrir o PR', () => {
      const guide = deriveGuide(finished({ delivery: deliveryOf([pr({ state: 'merged' })]) }));
      expect(states(guide)).toMatchObject({ implement: 'done', deliver: 'done' });
      expect(guide.tone).toBe('success');
      expect(guide.actions.slice(0, 2)).toEqual(['open-pr', 'see-pr']);
      expect(guide.actions).not.toContain('check-delivery');
    });

    it('fechado sem merge pede atenção e deixa entregar de novo', () => {
      const guide = deriveGuide(finished({ delivery: deliveryOf([pr({ state: 'closed' })]) }));
      expect(states(guide)).toMatchObject({ implement: 'done', deliver: 'attention' });
      expect(guide.actions.slice(0, 3)).toEqual(['open-pr', 'show-handoff', 'see-pr']);
    });

    it('só oferece ver o PR no Spock quando há PR', () => {
      expect(deriveGuide(finished({ handedOff: true, delivery: deliveryOf([]) })).actions).not.toContain('see-pr');
    });

    it('análise que não terminou ignora o PR', () => {
      const guide = deriveGuide(base({ state: 'failed', delivery: deliveryOf([pr()]) }));
      expect(guide.actions).toEqual(['retry', 'new-request']);
      expect(guide.chips).toEqual([]);
    });
  });

  it('execução que não terminou não promete implementação nem aceita entrega', () => {
    for (const state of ['failed', 'cancelled', 'requires_intervention']) {
      const guide = deriveGuide(base({ state, handedOff: true }));
      expect(guide.journey.map((step) => step.id)).not.toContain('implement');
      expect(guide.actions).toEqual(['retry', 'new-request']);
      expect(guide.headline).not.toMatch(/Entregue/);
    }
  });

  it('esperando aprovação, a implementação ainda não é oferecida', () => {
    const guide = deriveGuide(base({ state: 'awaiting_approval', handedOff: true }));
    expect(guide.actions).toEqual(['jump-approval']);
    expect(states(guide)).toMatchObject({ implement: 'upcoming' });
  });
});

describe('deriveGuide · agente visto pelo motor (rodando fora do aplicativo)', () => {
  const agent = (over: Partial<AgentActivity> = {}): AgentActivity => ({
    projectId: 'p-1',
    branch: 'spock/feat/APP-1-painel',
    status: 'working',
    environmentReady: true,
    agent: 'claude-code',
    summary: 'Testes passando',
    startedAt: '2026-12-18T14:00:00+00:00',
    lastSignalAt: '2026-12-18T14:10:00+00:00',
    finishedAt: null,
    stallAfterMinutes: 20,
    baseBranch: 'develop',
    stacked: false,
    work: {
      branchExists: true,
      commitsAhead: 2,
      head: 'a1b2c3d4e5f6',
      lastCommitAt: null,
      uncommittedFiles: 1,
      lastChangeAt: null
    },
    pullRequest: null,
    milestones: [],
    limitations: [],
    ...over
  });
  const finished = (over: Partial<GuideInput> = {}) =>
    base({
      state: 'completed_with_limitations',
      events: [started('architecture'), completed('architecture')],
      result: result({ impact: { schema: 'engineering.impact.v1', areas: ['servico'], risks: [], evidence: [] } }),
      ...over
    });

  it('sem agente: nada muda, e "Implementar com o agente" segue sendo o gesto', () => {
    for (const given of [
      null,
      agent({ status: 'none', work: { ...agent().work, commitsAhead: 0, uncommittedFiles: 0 } })
    ]) {
      const guide = deriveGuide(finished({ agent: given }));
      expect(guide.actions[0]).toBe('implement');
      expect(states(guide)).toMatchObject({ implement: 'upcoming', deliver: 'upcoming' });
      expect(guide.journey.find((step) => step.id === 'implement')?.label).toBe('Implementação');
    }
  });

  it('trabalhando: diz que a implementação está em andamento, com último sinal e commits, e some o "Implementar"', () => {
    const guide = deriveGuide(finished({ agent: agent() }));
    expect(guide.headline).toBe('Implementação em andamento');
    expect(guide.tone).toBe('info');
    expect(guide.detail).toMatch(/claude-code está trabalhando/);
    expect(guide.detail).toMatch(/2 commits na branch e 1 arquivo alterado sem commit/);
    expect(guide.detail).toMatch(/Último sinal/);
    expect(guide.detail).toMatch(/Testes passando/);
    expect(guide.actions).not.toContain('implement');
    expect(guide.actions).toContain('show-handoff');
    expect(states(guide)).toMatchObject({ implement: 'current', deliver: 'upcoming' });
    expect(guide.journey.find((step) => step.id === 'implement')?.label).toBe('Implementação em andamento');
    expect(guide.chips).toContainEqual({ id: 'agent', label: 'Agente trabalhando', tone: 'neutral' });
    expect(guide.chips).toContainEqual({ id: 'commits', label: '2 commits', tone: 'neutral' });
  });

  it('parado: pede atenção sem prometer nada e sem acusar o agente', () => {
    const guide = deriveGuide(finished({ agent: agent({ status: 'stalled' }) }));
    expect(guide.tone).toBe('warning');
    expect(guide.headline).toBe('O agente parou de dar sinal: precisa de atenção');
    expect(guide.detail).toMatch(/20 minutos/);
    expect(guide.detail).toMatch(/terminado sem avisar, travado ou estar esperando você/);
    expect(guide.detail).toMatch(/não vê dentro do agente/);
    expect(states(guide)).toMatchObject({ implement: 'attention' });
    expect(guide.chips).toContainEqual({ id: 'agent', label: 'Agente sem sinal', tone: 'warning' });
    expect(guide.actions).not.toContain('implement');
  });

  it('falhou: é falha da implementação, com a frase do agente, e deixa pedir de novo', () => {
    const guide = deriveGuide(finished({ agent: agent({ status: 'failed', summary: 'Testes não passam' }) }));
    expect(guide.tone).toBe('danger');
    expect(guide.headline).toBe('O agente não conseguiu terminar');
    expect(guide.detail).toMatch(/Testes não passam/);
    expect(states(guide)).toMatchObject({ implement: 'failed' });
    expect(guide.actions).toContain('show-handoff');
  });

  it('bloqueado: diz que o agente espera uma resposta da pessoa', () => {
    const guide = deriveGuide(finished({ agent: agent({ status: 'blocked', summary: 'Qual credencial usar?' }) }));
    expect(guide.tone).toBe('warning');
    expect(guide.headline).toBe('O agente parou esperando você');
    expect(guide.detail).toMatch(/Qual credencial usar\?/);
    expect(states(guide)).toMatchObject({ implement: 'attention' });
  });

  it('concluído sem PR: implementação concluída, entrega ainda não, e a busca pelo PR é o gesto principal', () => {
    const guide = deriveGuide(
      finished({ agent: agent({ status: 'completed', finishedAt: '2026-12-18T14:30:00+00:00' }) })
    );
    expect(guide.headline).toBe('Implementação concluída: falta o PR');
    expect(states(guide)).toMatchObject({ implement: 'done', deliver: 'current' });
    expect(guide.journey.find((step) => step.id === 'implement')?.label).toBe('Implementação concluída');
    expect(guide.actions.slice(0, 2)).toEqual(['find-pr', 'check-delivery']);
    expect(guide.chips).toContainEqual({ id: 'agent', label: 'Agente concluiu', tone: 'success' });
  });

  it('com PR aberto pela branch: Entrega: PR aberto, mesmo sem o Spock ter sincronizado o PR', () => {
    const guide = deriveGuide(
      finished({
        agent: agent({
          status: 'completed',
          pullRequest: {
            number: 31,
            url: 'https://example.test/pr/31',
            state: 'open',
            base: 'develop',
            head: 'spock/feat/APP-1-painel',
            source: 'provider'
          }
        })
      })
    );
    expect(guide.headline).toBe('PR #31 aberto: falta conferir e mesclar');
    expect(states(guide)).toMatchObject({ implement: 'done', deliver: 'current' });
    expect(guide.journey.find((step) => step.id === 'deliver')?.label).toBe('Entrega: PR aberto');
    expect(guide.actions).toEqual(expect.arrayContaining(['find-pr', 'open-pr']));
    expect(guide.actions).not.toContain('implement');
    expect(guide.chips).toContainEqual({ id: 'pr', label: 'PR #31 aberto', tone: 'neutral' });
  });

  it('PR empilhado: avisa que a base é a branch de outra tarefa, não a principal', () => {
    const guide = deriveGuide(
      finished({
        agent: agent({
          status: 'completed',
          stacked: true,
          baseBranch: 'spock/feat/APP-0-anterior',
          pullRequest: {
            number: 32,
            url: null,
            state: 'open',
            base: 'spock/feat/APP-0-anterior',
            head: 'spock/feat/APP-1-painel',
            source: 'provider'
          }
        })
      })
    );
    expect(guide.detail).toMatch(/empilhado: a base dele é a branch spock\/feat\/APP-0-anterior, não a principal/);
    expect(guide.chips).toContainEqual({
      id: 'stacked',
      label: 'Empilhado sobre spock/feat/APP-0-anterior',
      tone: 'warning'
    });
    expect(guide.actions).not.toContain('open-pr');
  });

  it('PR só informado pelo agente: diz que o provedor ainda não o confirmou', () => {
    const guide = deriveGuide(
      finished({
        agent: agent({
          status: 'completed',
          pullRequest: {
            number: 33,
            url: 'https://example.test/pr/33',
            state: 'declared',
            base: null,
            head: 'spock/feat/APP-1-painel',
            source: 'agent'
          }
        })
      })
    );
    expect(guide.detail).toMatch(/o provedor ainda não o confirmou/);
    expect(guide.chips).toContainEqual({ id: 'pr', label: 'PR #33 informado pelo agente', tone: 'neutral' });
  });

  it('o PR que o Spock sincronizou vale mais do que o achado pela branch, e o agente só soma chips', () => {
    const guide = deriveGuide(
      finished({
        delivery: deliveryOf([pr()]),
        agent: agent({
          status: 'completed',
          pullRequest: { number: 31, url: null, state: 'open', base: 'develop', head: 'x', source: 'provider' }
        })
      })
    );
    expect(guide.headline).toBe('PR #11 aberto: falta conferir e mesclar');
    expect(guide.actions.slice(0, 3)).toEqual(['check-delivery', 'open-pr', 'see-pr']);
    expect(guide.chips.map((chip) => chip.id)).toEqual(expect.arrayContaining(['pr', 'agent', 'commits']));
  });

  it('o agente só conta numa análise que terminou', () => {
    const guide = deriveGuide(base({ state: 'failed', agent: agent() }));
    expect(guide.actions).toEqual(['retry', 'new-request']);
    expect(guide.headline).not.toMatch(/Implementação/);
  });
});
