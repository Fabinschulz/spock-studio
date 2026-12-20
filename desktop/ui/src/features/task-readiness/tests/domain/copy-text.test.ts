import notAssessedFixture from '@contracts/fixtures/golden/task-readiness-not-assessed.json';
import viewFixture from '@contracts/fixtures/golden/task-readiness-view.json';
import { describe, expect, it } from 'vitest';

import { taskReadinessViewSchema } from '@/shared/schema';

import { buildContextText, buildQuestionText, openQuestions } from '../../domain/copy-text';

// A visão sai do motor (golden do teste C#): o texto copiado é montado do que o motor respondeu de verdade.
const view = () => taskReadinessViewSchema.parse(viewFixture);

describe('texto para copiar da tarefa impedida', () => {
  it('diz o que a tarefa pede, por que está parada e numera as perguntas obrigatórias com o porquê e quem costuma responder', () => {
    const text = buildContextText(view());

    expect(text).toContain('Tarefa APP-7: Alterar o endpoint de pedidos e a migração das colunas');
    expect(text).toContain('O que a tarefa pede:');
    expect(text).toContain('Situação: impedida.');
    expect(text).toMatch(/destas 2 informações/);
    expect(text).toMatch(/^1\. /m);
    expect(text).toMatch(/^2\. /m);
    expect(text).toContain('Por que importa:');
    expect(text).toContain('Quem costuma responder:');
  });

  it('explica em uma frase os termos técnicos que o próprio texto usa e não inventa os que não usa', () => {
    const text = buildContextText(view());

    expect(text).toMatch(/Termos: .*endpoint é o endereço/);
    expect(text).not.toContain('backfill é');
  });

  it('traz o impacto em uma linha e fecha com o convite para responder, curto e educado', () => {
    const text = buildContextText(view());

    expect(text).toMatch(/^Impacto: .*\.$/m);
    expect(text.trimEnd().endsWith('Pode responder por aqui ou direto na tarefa. Obrigado!')).toBe(true);
    expect(text.length).toBeLessThan(2500);
  });

  it('é texto simples, sem travessão e sem dado interno do motor', () => {
    const text = buildContextText(view());

    expect(text).not.toMatch(/[\u2014\u2013]/);
    expect(text).not.toMatch(/q-[a-z-]+|inputHash|ruleSet|[0-9a-f]{40,}/);
  });

  it('a pergunta avulsa leva a tarefa, a pergunta, o porquê e quem responde', () => {
    const current = view();
    const [first] = openQuestions(current).blocking;

    const text = buildQuestionText(current, first!);

    expect(text).toContain('Tarefa APP-7');
    expect(text).toContain(`Pergunta: ${first!.text}`);
    expect(text).toContain(`Por que importa: ${first!.why}`);
    expect(text).toContain('Quem costuma responder:');
    expect(text.trimEnd().endsWith('Obrigado!')).toBe(true);
  });

  it('só as perguntas abertas entram na lista: as já respondidas ficam de fora', () => {
    const current = view();
    const answered = current.round!.questions.filter((question) => question.status === 'answered');
    expect(answered.length).toBeGreaterThan(0);

    const text = buildContextText(current);

    for (const question of answered) expect(text).not.toContain(question.text);
  });

  it('a opcional dispensada aparece à parte, com o motivo que a pessoa escreveu, e não conta como pergunta em aberto', () => {
    const current = view();
    const dismissed = current.round!.questions.find((question) => question.status === 'dismissed')!;
    const reason = dismissed.answers.find((answer) => answer.kind === 'dismiss')!;

    const text = buildContextText(current);

    expect(text).toContain('Perguntas opcionais dispensadas (o motivo foi registrado):');
    expect(text).toContain(dismissed.text);
    expect(text).toContain(`Motivo: ${reason.text}`);
    expect(text.indexOf(dismissed.text)).toBeGreaterThan(text.indexOf('Perguntas opcionais dispensadas'));
    expect(openQuestions(current).optional).toHaveLength(0);
    expect(text).not.toMatch(/[\u2014\u2013]/);
  });

  it('sem pergunta aberta o texto diz isso em vez de inventar pedido', () => {
    const released = {
      ...view(),
      state: 'implementable' as const,
      round: {
        ...view().round!,
        questions: view().round!.questions.map((question) => ({ ...question, status: 'answered' as const }))
      }
    };

    const text = buildContextText(released);

    expect(text).toContain('nenhuma pergunta obrigatória em aberto');
  });

  it('a tarefa nunca avaliada não gera pergunta nenhuma', () => {
    const text = buildContextText(taskReadinessViewSchema.parse(notAssessedFixture));

    expect(text).not.toMatch(/^1\. /m);
  });
});
