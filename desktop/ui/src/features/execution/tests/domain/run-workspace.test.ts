import { describe, expect, it } from 'vitest';

import type { TimelineEvent } from '@/shared/schema';

import {
  deriveEvidence,
  deriveStages,
  evidenceCaption,
  evidenceOrigin,
  failureHint,
  overviewOfEvidence,
  riskLabel,
  type EvidenceView
} from '../../domain/run-workspace';

const event = (seq: number, type: string, data: Record<string, unknown> = {}): TimelineEvent => ({ seq, type, data });

const CATALOGUE: Record<string, TimelineEvent> = {
  retrievalStarted: event(0, 'context.retrieval.started'),
  retrieved: event(1, 'context.retrieved', { chunkId: 'a#1', filePath: 'a.md', score: 1.5, hash: 'f'.repeat(64) }),
  planningStarted: event(2, 'agent.started', { agentId: 'planning', agentVersion: '1' }),
  planningCompleted: event(3, 'agent.completed', { agentId: 'planning' }),
  architectureStarted: event(4, 'agent.started', { agentId: 'architecture', agentVersion: '2' }),
  architectureCompleted: event(5, 'agent.completed', { agentId: 'architecture' }),
  evalStarted: event(6, 'eval.started', { evalId: 'EV-JUDGE-001', kind: 'model' }),
  evalCompleted: event(7, 'eval.completed', { evalId: 'EV-JUDGE-001', kind: 'model', outcome: 'passed' }),
  approval: event(8, 'approval.required', { approvalId: 'apr-0123456789ab', actions: [] })
};
const STATES = ['running', 'awaiting_approval', 'completed', 'completed_with_limitations', 'failed', 'cancelled'];

function ids(events: TimelineEvent[], state: string) {
  return deriveStages(events, state).map((stage) => stage.id);
}

describe('etapas da execução', () => {
  it('sem eventos e sem estado final não há etapa alguma', () => {
    expect(ids([], 'running')).toEqual([]);
    expect(ids([], 'awaiting_approval')).toEqual([]);
  });

  it('nenhuma etapa aparece sem um evento que a sustente, para qualquer combinação de eventos e de estados', () => {
    const names = Object.keys(CATALOGUE);
    let checked = 0;
    for (let mask = 0; mask < 1 << names.length; mask += 1) {
      const events = names.filter((_, bit) => mask & (1 << bit)).map((name) => CATALOGUE[name]!);
      const has = (type: string, agent?: string) =>
        events.some((e) => e.type === type && (agent === undefined || e.data.agentId === agent));
      for (const state of STATES) {
        const found = ids(events, state);
        if (found.includes('context')) expect(has('context.retrieval.started') || has('context.retrieved')).toBe(true);
        if (found.includes('agent-planning'))
          expect(has('agent.started', 'planning') || has('agent.completed', 'planning')).toBe(true);
        if (found.includes('agent-architecture'))
          expect(has('agent.started', 'architecture') || has('agent.completed', 'architecture')).toBe(true);
        if (found.includes('evaluation')) expect(has('eval.started') || has('eval.completed')).toBe(true);
        if (found.includes('approval')) expect(has('approval.required')).toBe(true);
        // O resultado depende do estado, nunca de um evento inventado.
        expect(found.includes('outcome')).toBe(
          ['completed', 'completed_with_limitations', 'failed', 'cancelled'].includes(state)
        );
        // E o contrário: o que tem evento aparece.
        expect(found.includes('approval')).toBe(has('approval.required'));
        expect(found.includes('agent-planning')).toBe(
          has('agent.started', 'planning') || has('agent.completed', 'planning')
        );
        checked += 1;
      }
    }
    expect(checked).toBe((1 << names.length) * STATES.length);
  });

  it('segue a ordem do grafo e diz a versão do papel que o evento trouxe', () => {
    const events = Object.values(CATALOGUE).reverse();
    const stages = deriveStages(events, 'awaiting_approval');
    expect(stages.map((stage) => stage.id)).toEqual([
      'context',
      'agent-planning',
      'agent-architecture',
      'evaluation',
      'approval'
    ]);
    expect(stages.find((stage) => stage.id === 'agent-architecture')?.detail).toBe('Versão 2');
    expect(stages.find((stage) => stage.id === 'context')?.detail).toBe('1 trecho(s) recuperado(s)');
    expect(stages.find((stage) => stage.id === 'approval')).toMatchObject({ glyph: 'running' });
  });

  it('cada etapa diz quem a conduz: o Spock, uma verificação ou a pessoa', () => {
    const events = Object.values(CATALOGUE).reverse();
    const actorOf = (id: string) => deriveStages(events, 'awaiting_approval').find((stage) => stage.id === id)?.actor;
    expect(actorOf('context')).toBe('spock');
    expect(actorOf('agent-planning')).toBe('spock');
    expect(actorOf('evaluation')).toBe('check');
    expect(actorOf('approval')).toBe('person');
  });

  it('uma etapa que começou e não terminou fica "em andamento" enquanto roda e "falhou" se a execução falhou', () => {
    const events = [CATALOGUE.planningStarted!];
    expect(deriveStages(events, 'running')[0]).toMatchObject({ id: 'agent-planning', glyph: 'running' });
    expect(deriveStages(events, 'failed')[0]).toMatchObject({ glyph: 'failed' });
    expect(deriveStages(events, 'cancelled')[0]).toMatchObject({ glyph: 'skipped' });
    expect(deriveStages([...events, CATALOGUE.planningCompleted!], 'failed')[0]).toMatchObject({ glyph: 'done' });
  });

  it('um agente que a tela não conhece aparece pelo id, sem nome inventado', () => {
    const stages = deriveStages([event(0, 'agent.started', { agentId: 'auditor' })], 'running');
    expect(stages).toEqual([{ id: 'agent-auditor', label: 'auditor', actor: 'spock', glyph: 'running', detail: null }]);
  });

  describe('aprovação por regra', () => {
    const granted = event(9, 'approval.auto_granted', {
      approvalId: 'apr-0123456789ab',
      ruleIds: ['rul-0123456789ab'],
      actionIds: ['act-a']
    });
    const approvalOf = (events: TimelineEvent[], state: string) =>
      deriveStages(events, state).find((stage) => stage.id === 'approval');

    it('a aprovação aparece como decidida pela regra e nunca como esperando a pessoa', () => {
      expect(approvalOf([granted], 'running')).toEqual({
        id: 'approval',
        label: 'Aprovação',
        actor: 'spock',
        glyph: 'done',
        detail: 'Aprovada pela regra "sempre permitir"'
      });
      // Mesmo que o estado ainda diga que há pausa: quem decidiu foi a regra.
      expect(approvalOf([CATALOGUE.approval!, granted], 'awaiting_approval')).toMatchObject({ glyph: 'done' });
    });

    it('uma pausa nova, depois da aprovada por regra, volta a esperar a pessoa', () => {
      const next = event(10, 'approval.required', { approvalId: 'apr-ffffffffffff', actions: [] });

      expect(approvalOf([granted, next], 'awaiting_approval')).toMatchObject({
        glyph: 'running',
        detail: 'Esperando a sua decisão'
      });
    });

    it('sem nenhum dos dois eventos não há etapa de aprovação', () => {
      expect(approvalOf([CATALOGUE.planningStarted!], 'running')).toBeUndefined();
    });
  });
});

describe('evidências', () => {
  const result = {
    evidence: [
      {
        chunkId: 'a#1',
        filePath: 'a.md',
        excerpt: 'texto',
        score: 1.5,
        hash: 'abcdef0123456789'.repeat(4),
        freshness: 'changed' as const
      },
      { chunkId: 'b#1', filePath: 'b.md', excerpt: '' }
    ],
    impact: { evidence: ['a#1'] }
  };

  it('com o resultado, mostra origem, pontuação, versão abreviada e se o impacto citou o trecho', () => {
    expect(deriveEvidence([], result)).toEqual([
      {
        chunkId: 'a#1',
        filePath: 'a.md',
        excerpt: 'texto',
        score: 1.5,
        hash: 'abcdef012345',
        citedByImpact: true,
        freshness: 'changed'
      },
      {
        chunkId: 'b#1',
        filePath: 'b.md',
        excerpt: null,
        score: null,
        hash: null,
        citedByImpact: false,
        freshness: null
      }
    ]);
  });

  it('antes do resultado, usa só os eventos de recuperação e não inventa o texto', () => {
    const live = deriveEvidence(
      [CATALOGUE.retrieved!, event(9, 'context.retrieved', { filePath: 'sem-chunk.md' })],
      null
    );
    expect(live).toEqual([
      {
        chunkId: 'a#1',
        filePath: 'a.md',
        excerpt: null,
        score: 1.5,
        hash: 'ffffffffffff',
        citedByImpact: false,
        freshness: null
      }
    ]);
  });

  it('sem resultado e sem evento não há evidência', () => {
    expect(deriveEvidence([], null)).toEqual([]);
  });

  it('a âncora interna da seção vira o nome da seção e o id cru não aparece', () => {
    expect(evidenceCaption('docs/arquitetura.md#h:6.5-camadas')).toBe('Trecho da seção 6.5 camadas');
    expect(evidenceCaption('docs/arquitetura.md#h:6.5-camadas')).not.toContain('#h:');
    expect(evidenceCaption('docs/nota.md#1')).toBe('Trecho docs/nota.md#1');
    expect(evidenceCaption('docs/vazio.md#h:')).toBe('Trecho do arquivo');
  });
});

describe('visão geral das evidências', () => {
  const view = (chunkId: string, filePath: string, score: number | null, citedByImpact = false): EvidenceView => ({
    chunkId,
    filePath,
    excerpt: null,
    score,
    hash: null,
    citedByImpact,
    freshness: null
  });

  it('separa o que é do projeto do que é referência documental e conta cada grupo', () => {
    expect(evidenceOrigin('src/app.ts')).toBe('project');
    expect(evidenceOrigin('@reference/catalogo/backend.md')).toBe('reference');

    const overview = overviewOfEvidence([
      view('a', 'docs/a.md', 0.03, true),
      view('b', '@reference/c/b.md', 0.02),
      view('c', 'src/c.ts', 0.01)
    ]);

    expect(overview).toMatchObject({ total: 3, project: 2, reference: 1, cited: 1, ranked: true });
    expect(overview.groups.map((group) => [group.label, group.items.map((item) => item.chunkId)])).toEqual([
      ['Do projeto', ['a', 'c']],
      ['Referências', ['b']]
    ]);
  });

  it('dá a posição entre os trechos da execução, e empate divide a posição', () => {
    const overview = overviewOfEvidence([
      view('a', 'a.md', 0.016393),
      view('b', 'b.md', 0.016493),
      view('c', 'c.md', 0.016393)
    ]);

    const rank = (id: string) => overview.groups[0]!.items.find((item) => item.chunkId === id)!.rank;
    expect([rank('b'), rank('a'), rank('c')]).toEqual([1, 2, 2]);
    // O primeiro da lista é o de posição 1, mesmo vindo depois na ordem do motor.
    expect(overview.groups[0]!.items[0]!.chunkId).toBe('b');
  });

  it('a barra é proporcional ao primeiro trecho, não um percentual de acerto', () => {
    const overview = overviewOfEvidence([view('a', 'a.md', 0.04), view('b', 'b.md', 0.02)]);

    expect(overview.groups[0]!.items.map((item) => item.share)).toEqual([1, 0.5]);
  });

  it('um trecho só, ou trecho sem pontuação, não tem posição para mostrar', () => {
    expect(overviewOfEvidence([view('a', 'a.md', 0.03)])).toMatchObject({ ranked: false });
    expect(overviewOfEvidence([view('a', 'a.md', 0.03)]).groups[0]!.items[0]).toMatchObject({
      rank: null,
      share: null
    });

    const partial = overviewOfEvidence([view('a', 'a.md', 0.03), view('b', 'b.md', null)]);
    expect(partial.ranked).toBe(false);
    expect(partial.groups[0]!.items.map((item) => item.rank)).toEqual([null, null]);
  });

  it('sem evidência não há grupo', () => {
    expect(overviewOfEvidence([])).toMatchObject({ total: 0, ranked: false, groups: [], toReview: [] });
  });

  it('só o que mudou ou sumiu pede conferência, uma linha por arquivo, e igual ou não conferido não entra', () => {
    const withState = (chunkId: string, filePath: string, freshness: EvidenceView['freshness']): EvidenceView => ({
      ...view(chunkId, filePath, 0.01),
      freshness
    });

    const overview = overviewOfEvidence([
      withState('a#1', 'src/a.ts', 'changed'),
      withState('a#2', 'src/a.ts', 'changed'),
      withState('b#1', 'src/b.ts', 'missing'),
      withState('c#1', 'src/c.ts', 'current'),
      withState('d#1', 'src/d.ts', 'unknown'),
      withState('e#1', '@reference/x/e.md', 'unknown'),
      withState('f#1', 'src/f.ts', null)
    ]);

    expect(overview.toReview.map((entry) => [entry.filePath, entry.freshness, entry.label])).toEqual([
      ['src/a.ts', 'changed', 'Mudou depois de indexado'],
      ['src/b.ts', 'missing', 'O arquivo não existe mais']
    ]);
    expect(overviewOfEvidence([withState('c#1', 'src/c.ts', 'current')]).toReview).toEqual([]);
  });
});

describe('textos por código', () => {
  it('só explica o que conhece e devolve o código quando não conhece', () => {
    expect(failureHint('AI_RUNTIME_UNAVAILABLE')).toMatch(/parou ou não respondeu/);
    expect(failureHint('CODIGO_NOVO')).toBeNull();
    expect(riskLabel('sem-evidencia')).toMatch(/Sem trechos/);
    expect(riskLabel('risco-novo')).toBe('risco-novo');
  });
});
