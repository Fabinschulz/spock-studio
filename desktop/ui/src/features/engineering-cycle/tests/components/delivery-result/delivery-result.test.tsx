import evaluationFixture from '@contracts/fixtures/golden/quality-delivery-evaluation.json';
import { cleanup, render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { afterEach, describe, expect, it } from 'vitest';

import { EngineError } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import type { PipelineTask } from '@/shared/schema/pipeline';
import { expectNoA11yViolations } from '@/test/a11y';
import { baseTask, fakeCycleEngine, withArtifacts } from '@/test/cycle-engine';

import { followCycle } from '../../../domain/followed-cycle';
import { CycleFollow } from '../../../components/cycle-follow';

afterEach(cleanup);

type ArtifactPatch = Parameters<typeof withArtifacts>[1][number];
const artifact = (kind: string, basis: 'observed' | 'declared', facts: Record<string, string>): ArtifactPatch => ({
  kind,
  basis,
  facts,
  superseded: false
});

const observed = withArtifacts(baseTask, [
  artifact('change_set', 'observed', { committed: '3', uncommitted: '0' }),
  artifact('review_report', 'observed', { verdict: 'approved', findings: '0' }),
  artifact('context_package', 'observed', { role: 'implementer', sources: '1', omitted: '1' })
]);
const withPr: PipelineTask = {
  ...observed,
  branch: 'feat/abc-1-frete',
  pullRequest: { number: 12, url: 'https://github.com/org/repo/pull/12' }
};
const declaredOnly = withArtifacts(baseTask, [
  artifact('change_set', 'declared', { committed: '2', uncommitted: '0' }),
  artifact('test_report', 'declared', { result: 'passed', runs: '9', failed: '0' })
]);

const contextDelivery = {
  delivery: {
    id: 'ref-2',
    deliveredAt: '2026-12-17T10:00:00Z',
    intent: 'implement',
    focus: null,
    channel: 'engine',
    client: null,
    consumer: 'agent',
    contextVersion: 'v1',
    indexGeneration: null,
    budgetTokens: 1000,
    usedTokens: 800,
    tokenMethod: 'estimate',
    composedAt: '2026-12-17T10:00:00Z',
    reused: false,
    packageHash: 'h',
    sources: [
      {
        section: 'evidence',
        source: 'index',
        ref: 'src/Frete.cs#L1',
        hash: 'h1',
        classification: 'code',
        freshness: 'fresh',
        observedAt: null
      }
    ],
    omitted: 1,
    omittedItems: [
      { section: 'evidence', ref: 'src/Grande.cs#L1', code: 'budget', reason: 'Estourou o orçamento de contexto.' }
    ]
  }
};

function show(task: PipelineTask, handlers: Parameters<typeof fakeCycleEngine>[0] = {}) {
  const engine = fakeCycleEngine({ ...handlers, task });
  const view = render(
    <AppProviders>
      <MemoryRouter>
        <CycleFollow
          client={engine.client}
          projectId="p-000000000001"
          followed={followCycle([{ key: task.key, blockedBy: null }])!}
          onShow={() => {}}
          onClose={() => {}}
        />
      </MemoryRouter>
    </AppProviders>
  );
  return { ...view, engine };
}

const withEvaluation = {
  'quality.delivery.evaluate': () => evaluationFixture,
  'context.deliveries.get': () => contextDelivery
};
const panel = () => screen.findByRole('region', { name: 'Resultado da tarefa' });

describe('DeliveryResult na Home', () => {
  it('não aparece, nem lê nada, enquanto o ciclo não tem mudança nem avaliação', async () => {
    const { engine } = show(baseTask);
    await screen.findByRole('region', { name: 'Execução da tarefa' });

    expect(screen.queryByRole('region', { name: 'Resultado da tarefa' })).not.toBeInTheDocument();
    expect(engine.methods()).not.toContain('quality.delivery.evaluate');
    expect(engine.methods()).not.toContain('context.deliveries.get');
  });

  it('aparece no topo do ciclo, antes do painel de execução, com as leituras separadas', async () => {
    const { container, engine } = show(withPr, { handlers: withEvaluation });
    const result = await panel();

    const execution = screen.getByRole('region', { name: 'Execução da tarefa' });
    expect(result.compareDocumentPosition(execution) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    for (const name of [
      'Alterações',
      'Progresso',
      'Cobertura',
      'Qualidade',
      'Inteligência',
      'Confiança',
      'Riscos',
      'Pull request'
    ]) {
      expect(within(result).getByRole('heading', { level: 4, name })).toBeInTheDocument();
    }
    expect(engine.methods()).toEqual(expect.arrayContaining(['quality.delivery.evaluate', 'context.deliveries.get']));
    expect(within(result).getByText(/Não existe nota única de qualidade/)).toBeInTheDocument();
    await screen.findByText('1 de 2 critérios');
    await expectNoA11yViolations(container);
  });

  it('o pedido, o que foi feito e o resultado saem dos registros do ciclo', async () => {
    show(withPr, { handlers: withEvaluation });
    const result = await panel();

    expect(within(result).getByText('Pedido').nextElementSibling).toHaveTextContent(/^ABC-1/);
    expect(within(result).getByText('O que foi feito').nextElementSibling).toHaveTextContent(
      /3 arquivos alterados em commits; pull request #12 ligado/
    );
    expect(within(result).getByText('Resultado').nextElementSibling).toHaveTextContent(/^Em andamento:/);
  });

  it('cada leitura traz o selo de origem e, no valor, só o que o motor devolveu', async () => {
    show(withPr, { handlers: withEvaluation });
    const result = await panel();
    await within(result).findByText('1 de 2 critérios');

    const coverage = within(within(result).getByRole('region', { name: 'Cobertura' }));
    expect(coverage.getByText('Visto pelo Spock')).toBeInTheDocument();
    expect(coverage.getByText('1 de 2 critérios')).toBeInTheDocument();
    const quality = within(within(result).getByRole('region', { name: 'Qualidade' }));
    expect(quality.getByText('Revisão aprovada · 0 achados')).toBeInTheDocument();
    // Sem teste observado, "Não executado"; build, análise estática e cobertura de código não existem no ciclo.
    expect(quality.getByText('Não executado')).toBeInTheDocument();
    expect(quality.getAllByText('Sem dado')).toHaveLength(3);
  });

  it('mostra a hora do registro e avisa quando a leitura das alterações é anterior ao pull request', async () => {
    const old = withArtifacts(baseTask, [
      {
        ...artifact('change_set', 'observed', { committed: '0', uncommitted: '0' }),
        registeredAt: '2026-12-17T11:38:00+00:00'
      },
      {
        ...artifact('pull_request', 'observed', { state: 'open', draft: 'true' }),
        registeredAt: '2026-12-17T14:00:00+00:00'
      }
    ]);
    show({ ...old, pullRequest: { number: 12, url: 'https://github.com/org/repo/pull/12' } });
    const result = await panel();

    const changes = within(within(result).getByRole('region', { name: 'Alterações' }));
    expect(changes.getByText(/^Registrado /)).toBeInTheDocument();
    expect(changes.getByText(/anterior ao pull request/)).toBeInTheDocument();
  });

  it('o nome da leitura é alcançável por Tab e descreve o significado e o limite', async () => {
    const user = userEvent.setup();
    show(withPr, { handlers: withEvaluation });
    const result = await panel();
    await within(result).findByText('1 de 2 critérios');

    const label = within(result).getByRole('button', { name: 'Critérios de aceitação atendidos' });
    // Só o teclado: segue a ordem de Tab até a leitura, sem mouse.
    for (let step = 0; step < 80 && document.activeElement !== label; step++) await user.tab();

    expect(label).toHaveFocus();
    expect(label).toHaveAccessibleDescription(/Quantos critérios de aceitação/);
    expect(label).toHaveAccessibleDescription(/Limite: atender um critério no diff não prova/);
    expect(label).toHaveAccessibleDescription(/Origem: Visto pelo Spock/);
  });

  it('ao passar o mouse, a dica mostra o significado e o limite', async () => {
    const user = userEvent.setup();
    show(withPr, { handlers: withEvaluation });
    const result = await panel();
    await within(result).findByText('1 de 2 critérios');

    await user.hover(within(result).getByRole('button', { name: 'Critérios de aceitação atendidos' }));

    const tip = await screen.findByRole('tooltip');
    expect(tip).toHaveTextContent(/Limite: atender um critério no diff não prova/);
  });

  it('as listas de detalhe ficam recolhidas e trazem critérios, gates e itens de fora com motivo', async () => {
    show(withPr, { handlers: withEvaluation });
    const result = await panel();
    await within(result).findByText('1 de 2 critérios');

    expect(within(result).getByText('Detalhes de cobertura').closest('details')).not.toHaveAttribute('open');
    expect(within(result).getAllByText(/O cliente vê o frete na tela de pagamento/).length).toBeGreaterThan(0);
    expect(within(result).getByText(/DG-004/)).toBeInTheDocument();
    expect(within(result).getByText(/Estourou o orçamento de contexto\./)).toBeInTheDocument();
  });

  it('só declarado pelo agente: rotula como não conferido e não mostra número de testes', async () => {
    const { container } = show(declaredOnly);
    const result = await panel();

    const quality = within(within(result).getByRole('region', { name: 'Qualidade' }));
    expect(quality.getByText('Declarado: passaram')).toBeInTheDocument();
    expect(quality.getByText('Declarado pelo agente')).toBeInTheDocument();
    expect(quality.getAllByText('Declarado pelo agente, não conferido pelo Spock.').length).toBeGreaterThan(0);
    expect(within(result).queryByText(/9 de 9/)).not.toBeInTheDocument();
    // Sem revisão registrada a avaliação não existe: nada é lido nem inventado.
    expect(within(within(result).getByRole('region', { name: 'Cobertura' })).getByText('Sem dado')).toBeInTheDocument();
    await expectNoA11yViolations(container);
  });

  it('a avaliação que o motor não devolveu vira "Sem dado", nunca zero nem verde', async () => {
    show(withPr, {
      handlers: {
        'quality.delivery.evaluate': () => {
          throw new EngineError('EVALUATION_UNAVAILABLE', 'fora do ar');
        },
        'context.deliveries.get': () => contextDelivery
      }
    });
    const result = await panel();

    const coverage = within(await within(result).findByRole('region', { name: 'Cobertura' }));
    expect(await coverage.findByText(/Não consegui ler a avaliação da entrega agora/)).toBeInTheDocument();
    expect(coverage.getByText('Sem dado')).toBeInTheDocument();
    expect(within(result).queryByText(/critérios$/)).not.toBeInTheDocument();
  });
});
