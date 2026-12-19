import { describe, expect, it } from 'vitest';

import { deriveGuide } from '../../domain/run-guide';
import { base, completed, ev, result, started, states } from '../support/run-guide-fixtures';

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
