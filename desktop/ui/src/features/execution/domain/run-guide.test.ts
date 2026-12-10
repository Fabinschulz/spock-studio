import { describe, expect, it } from 'vitest';

import type { TimelineEvent, WorkflowSnapshot } from '@/shared/schema';

import { deriveGuide, type GuideInput } from './run-guide';

type Result = WorkflowSnapshot['result'];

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

  it('depois de entregue ao agente, falta conferir: a ação principal passa a ser conferir', () => {
    const guide = deriveGuide(finished({ handedOff: true }));
    expect(guide.headline).toBe('Entregue ao agente: falta conferir a entrega');
    expect(states(guide)).toMatchObject({ result: 'done', implement: 'current', deliver: 'upcoming' });
    expect(guide.actions.slice(0, 2)).toEqual(['check-delivery', 'show-handoff']);
    expect(guide.actions).not.toContain('implement');
    expect(guide.chips).toContainEqual({ id: 'handoff', label: 'Entregue ao agente', tone: 'success' });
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
