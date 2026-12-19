import type { TaskPullRequest } from '@/shared/schema';
import { describe, expect, it } from 'vitest';

import { deriveGuide } from '../../domain/run-guide';
import { base, deliveryOf, finishedAnalysis, pr, states } from '../support/run-guide-fixtures';

describe('deriveGuide · da análise ao PR', () => {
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
    const guide = deriveGuide(finishedAnalysis());
    expect(states(guide)).toMatchObject({ result: 'done', implement: 'upcoming', deliver: 'upcoming' });
    expect(guide.actions[0]).toBe('implement');
    expect(guide.next).toMatch(/Implementar com o agente/);
  });

  it('depois de entregue ao agente, falta achar o PR: a ação principal passa a ser procurá-lo', () => {
    const guide = deriveGuide(finishedAnalysis({ handedOff: true }));
    expect(guide.headline).toBe('Entregue ao agente: falta conferir a entrega');
    expect(states(guide)).toMatchObject({ result: 'done', implement: 'current', deliver: 'upcoming' });
    expect(guide.actions.slice(0, 3)).toEqual(['find-pr', 'check-delivery', 'show-handoff']);
    expect(guide.actions).not.toContain('implement');
    expect(guide.chips).toContainEqual({ id: 'handoff', label: 'Entregue ao agente', tone: 'success' });
  });

  it('com a Implementação concluída no ciclo, a tela para de oferecer implementar e diz que o agente implementou', () => {
    const guide = deriveGuide(finishedAnalysis({ implemented: true }));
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
      finishedAnalysis({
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
      finishedAnalysis({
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
      const guide = deriveGuide(finishedAnalysis({ delivery: deliveryOf([pr()]) }));
      expect(states(guide)).toMatchObject({ implement: 'done', deliver: 'current' });
    });

    it('check que falhou ou revisão que pede mudança chamam atenção', () => {
      const guide = deriveGuide(
        finishedAnalysis({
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

    describe('manchete com os checks', () => {
      const withChecks = (checks: TaskPullRequest['checks'], state = 'open') =>
        deriveGuide(finishedAnalysis({ delivery: deliveryOf([pr({ state, checks })]) }));

      it('com check falhando, não sugere que basta conferir e mesclar', () => {
        const guide = withChecks({ read: true, total: 3, passed: 2, failed: 1, running: 0, combinedStatus: null });
        expect(guide.headline).toBe('PR #11 aberto: um check falhou');
        expect(guide.headline).not.toMatch(/mesclar/);
        expect(guide.tone).toBe('warning');
        expect(guide.detail).toMatch(/não sabe a causa/);
        expect(guide.next).toMatch(/veja o que falhou/);
      });

      it('com mais de um check falhando, diz quantos', () => {
        const guide = withChecks({ read: true, total: 4, passed: 1, failed: 3, running: 0, combinedStatus: null });
        expect(guide.headline).toBe('PR #11 aberto: 3 checks falharam');
      });

      it('a ação principal passa a ser abrir o PR, nunca mesclar', () => {
        const guide = withChecks({ read: true, total: 3, passed: 2, failed: 1, running: 0, combinedStatus: null });
        expect(guide.actions.slice(0, 3)).toEqual(['open-pr', 'check-delivery', 'see-pr']);
      });

      it('com check falhando e outros rodando, diz que há outros rodando', () => {
        const guide = withChecks({ read: true, total: 3, passed: 0, failed: 1, running: 2, combinedStatus: null });
        expect(guide.headline).toBe('PR #11 aberto: um check falhou');
        expect(guide.detail).toMatch(/2 outros ainda estão rodando/);
      });

      it.each([
        ['rodando', { read: true, total: 3, passed: 2, failed: 0, running: 1, combinedStatus: null }],
        ['todos passaram', { read: true, total: 2, passed: 2, failed: 0, running: 0, combinedStatus: 'success' }],
        ['sem checks lidos', null],
        [
          'credencial sem alcance aos checks',
          { read: false, total: 0, passed: 0, failed: 2, running: 0, combinedStatus: null }
        ]
      ])('com checks %s, mantém a manchete de sempre', (_name, checks) => {
        const guide = withChecks(checks);
        expect(guide.headline).toBe('PR #11 aberto: falta conferir e mesclar');
        expect(guide.tone).toBe('info');
        expect(guide.actions.slice(0, 3)).toEqual(['check-delivery', 'open-pr', 'see-pr']);
      });

      it('check falhando num PR fechado ou mesclado não muda a manchete deles', () => {
        const failing = { read: true, total: 2, passed: 1, failed: 1, running: 0, combinedStatus: null };
        expect(withChecks(failing, 'merged').headline).toBe('PR #11 mesclado: tarefa entregue');
        expect(withChecks(failing, 'closed').headline).toBe('PR #11 foi fechado sem merge');
      });
    });

    it('PR sem nenhum revisor diz de quem é a revisão, para não se confundir com a revisão de código do Spock', () => {
      const guide = deriveGuide(
        finishedAnalysis({ delivery: deliveryOf([pr({ reviews: { approved: 0, changesRequested: 0, pending: 0 } })]) })
      );
      expect(guide.chips).toEqual(
        expect.arrayContaining([{ id: 'reviews', label: 'Ninguém revisou o PR ainda', tone: 'neutral' }])
      );
    });

    it('sem checks lidos, não afirma que passaram', () => {
      const guide = deriveGuide(finishedAnalysis({ delivery: deliveryOf([pr({ checks: null, reviews: null })]) }));
      expect(guide.chips.map((chip) => chip.id)).toEqual(['model', 'pr', 'changes']);
    });

    it('rascunho diz que o agente ainda não terminou', () => {
      const guide = deriveGuide(finishedAnalysis({ delivery: deliveryOf([pr({ state: 'draft' })]) }));
      expect(guide.headline).toMatch(/rascunho/);
      expect(states(guide)).toMatchObject({ deliver: 'current' });
    });

    it('mesclado conclui a trilha e só oferece abrir o PR', () => {
      const guide = deriveGuide(finishedAnalysis({ delivery: deliveryOf([pr({ state: 'merged' })]) }));
      expect(states(guide)).toMatchObject({ implement: 'done', deliver: 'done' });
      expect(guide.tone).toBe('success');
      expect(guide.actions.slice(0, 2)).toEqual(['open-pr', 'see-pr']);
      expect(guide.actions).not.toContain('check-delivery');
    });

    it('fechado sem merge pede atenção e deixa entregar de novo', () => {
      const guide = deriveGuide(finishedAnalysis({ delivery: deliveryOf([pr({ state: 'closed' })]) }));
      expect(states(guide)).toMatchObject({ implement: 'done', deliver: 'attention' });
      expect(guide.actions.slice(0, 3)).toEqual(['open-pr', 'show-handoff', 'see-pr']);
    });

    it('só oferece ver o PR no Spock quando há PR', () => {
      expect(deriveGuide(finishedAnalysis({ handedOff: true, delivery: deliveryOf([]) })).actions).not.toContain(
        'see-pr'
      );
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
