import { describe, expect, it } from 'vitest';

import type { AgentActivity } from '@/shared/schema';

import { deriveGuide } from '../../domain/run-guide';
import { base, deliveryOf, finishedAnalysis, pr, states } from '../support/run-guide-fixtures';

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
  it('sem agente: nada muda, e "Implementar com o agente" segue sendo o gesto', () => {
    for (const given of [
      null,
      agent({ status: 'none', work: { ...agent().work, commitsAhead: 0, uncommittedFiles: 0 } })
    ]) {
      const guide = deriveGuide(finishedAnalysis({ agent: given }));
      expect(guide.actions[0]).toBe('implement');
      expect(states(guide)).toMatchObject({ implement: 'upcoming', deliver: 'upcoming' });
      expect(guide.journey.find((step) => step.id === 'implement')?.label).toBe('Implementação');
    }
  });

  it('trabalhando: diz que a implementação está em andamento, com último sinal e commits, e some o "Implementar"', () => {
    const guide = deriveGuide(finishedAnalysis({ agent: agent() }));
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
    const guide = deriveGuide(finishedAnalysis({ agent: agent({ status: 'stalled' }) }));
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
    const guide = deriveGuide(finishedAnalysis({ agent: agent({ status: 'failed', summary: 'Testes não passam' }) }));
    expect(guide.tone).toBe('danger');
    expect(guide.headline).toBe('O agente não conseguiu terminar');
    expect(guide.detail).toMatch(/Testes não passam/);
    expect(states(guide)).toMatchObject({ implement: 'failed' });
    expect(guide.actions).toContain('show-handoff');
  });

  it('bloqueado: diz que o agente espera uma resposta da pessoa', () => {
    const guide = deriveGuide(
      finishedAnalysis({ agent: agent({ status: 'blocked', summary: 'Qual credencial usar?' }) })
    );
    expect(guide.tone).toBe('warning');
    expect(guide.headline).toBe('O agente parou esperando você');
    expect(guide.detail).toMatch(/Qual credencial usar\?/);
    expect(states(guide)).toMatchObject({ implement: 'attention' });
  });

  it('concluído sem PR: implementação concluída, entrega ainda não, e a busca pelo PR é o gesto principal', () => {
    const guide = deriveGuide(
      finishedAnalysis({ agent: agent({ status: 'completed', finishedAt: '2026-12-18T14:30:00+00:00' }) })
    );
    expect(guide.headline).toBe('Implementação concluída: falta o PR');
    expect(states(guide)).toMatchObject({ implement: 'done', deliver: 'current' });
    expect(guide.journey.find((step) => step.id === 'implement')?.label).toBe('Implementação concluída');
    expect(guide.actions.slice(0, 2)).toEqual(['find-pr', 'check-delivery']);
    expect(guide.chips).toContainEqual({ id: 'agent', label: 'Agente concluiu', tone: 'success' });
  });

  it('com PR aberto pela branch: Entrega: PR aberto, mesmo sem o Spock ter sincronizado o PR', () => {
    const guide = deriveGuide(
      finishedAnalysis({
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
      finishedAnalysis({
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
      finishedAnalysis({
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
      finishedAnalysis({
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
