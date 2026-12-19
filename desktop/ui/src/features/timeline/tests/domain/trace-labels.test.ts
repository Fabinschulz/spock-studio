import tracesFixture from '@contracts/fixtures/timeline/traces.json';
import { describe, expect, it } from 'vitest';

import { executionTracesSchema } from '@/shared/schema';

import {
  gapText,
  itemsText,
  lessonText,
  notCoveredText,
  stepKindLabel,
  stepOutcomeText,
  stepTitle,
  traceState
} from '../../domain/trace-labels';

const traces = executionTracesSchema.parse(tracesFixture);

describe('rótulos do Execution Trace', () => {
  it('todo estado, lacuna, tipo de passo e limite da fixture do motor tem texto em português', () => {
    for (const trace of traces.traces) {
      expect(traceState(trace.state).label).not.toBe(trace.state);
      for (const gap of trace.gaps) expect(gapText(gap)).not.toMatch(/não sabe descrever/);
      for (const step of trace.steps) expect(stepKindLabel(step.kind)).not.toBe(step.kind);
    }
    for (const code of traces.notCovered) expect(notCoveredText(code)).not.toBe(code);
  });

  it('os seis estados do motor têm palavra própria', () => {
    const labels = ['open', 'implementing', 'verifying', 'delivered', 'abandoned', 'closed'].map(
      (state) => traceState(state).label
    );
    expect(new Set(labels).size).toBe(6);
  });

  it('um estado ou uma lacuna que a tela não conhece aparece como veio, sem inventar sentido', () => {
    expect(traceState('paused')).toEqual({ label: 'paused', tone: 'neutral' });
    expect(gapText('novidade_do_motor')).toContain('novidade_do_motor');
    expect(notCoveredText('novidade_do_motor')).toBe('novidade_do_motor');
  });

  it('a lacuna de passo obrigatório diz qual passo não foi visto', () => {
    expect(gapText('required_step_not_seen:review')).toBe('O passo obrigatório "revisão" do pedido não foi visto.');
    expect(gapText('required_step_not_seen:version_check')).toContain('conferência de versões');
  });

  it('as lacunas falam em "não visto", nunca afirmam que algo não aconteceu', () => {
    expect(gapText('review_not_run_after_changes')).toContain('nenhuma revisão foi vista');
    expect(gapText('fix_requested_not_rechecked')).toContain('nenhuma revisão foi vista');
  });

  it('a decisão e o veredito aparecem em palavras e o desfecho só quando o registro o disse', () => {
    expect(stepTitle({ kind: 'decision', name: 'delivery_approved', outcome: '' })).toBe('Entrega aprovada');
    expect(stepTitle({ kind: 'review', name: 'working_tree', outcome: 'rejected' })).toBe('Revisão reprovada');
    expect(stepTitle({ kind: 'review', name: 'working_tree', outcome: '' })).toBe('Revisão');
    expect(stepTitle({ kind: 'tool', name: 'spock_git_changes', outcome: '' })).toBe('spock_git_changes');
    expect(stepOutcomeText({ kind: 'tool', outcome: 'refused' })).toBe('recusada');
    expect(stepOutcomeText({ kind: 'tool', outcome: '' })).toBeNull();
    expect(stepOutcomeText({ kind: 'boot', outcome: 'handoff' })).toBeNull();
  });

  it('a lição só aparece quando há sinal ou candidato proposto', () => {
    expect(lessonText({ signal: 'none', proposed: 0 })).toBeNull();
    expect(lessonText({ signal: 'root_cause_fix', proposed: 0 })).toContain('causa raiz');
    expect(lessonText({ signal: 'none', proposed: 2 })).toBe('Esta sessão propôs 2 candidatos de conhecimento.');
  });

  it('a contagem do passo diz o que conta: achados na revisão, fontes no contexto, itens na ferramenta', () => {
    expect(itemsText({ kind: 'review', items: 0 })).toBe('0 achados');
    expect(itemsText({ kind: 'context', items: 1 })).toBe('1 fonte');
    expect(itemsText({ kind: 'tool', items: 3 })).toBe('3 itens');
    expect(itemsText({ kind: 'tool', items: null })).toBeNull();
  });
});
