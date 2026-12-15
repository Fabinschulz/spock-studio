import { render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';

import bootProject from '@contracts/fixtures/boot/project.json';
import { bootResponseSchema } from '@/shared/schema';

import { BootResultCard } from './boot-result-card';

afterEach(() => vi.restoreAllMocks());

describe('BootResultCard', () => {
  it('linhas repetidas vindas do motor não geram chave duplicada', () => {
    const error = vi.spyOn(console, 'error').mockImplementation(() => undefined);
    const record = bootResponseSchema.parse(bootProject).boot;
    record.result!.problems = ['Mesma linha.', 'Mesma linha.'];
    record.result!.consulted = ['Igual.', 'Igual.'];

    render(<BootResultCard record={record} onOpen={vi.fn()} onChoose={vi.fn()} onDismiss={vi.fn()} />);

    expect(screen.getAllByText('Mesma linha.')).toHaveLength(2);
    expect(screen.getAllByText('Igual.')).toHaveLength(2);
    expect(error.mock.calls.flat().join(' ')).not.toMatch(/same key|unique "key"/);
  });

  it('um Boot sem resultado (interrompido) avisa em vez de mostrar um cartão vazio', () => {
    const record = bootResponseSchema.parse(bootProject).boot;
    render(
      <BootResultCard record={{ ...record, result: null }} onOpen={vi.fn()} onChoose={vi.fn()} onDismiss={vi.fn()} />
    );

    expect(screen.getByText(/interrompido antes de terminar/)).toBeInTheDocument();
  });
});

describe('BootResultCard · etapas', () => {
  it('sem etapas, como no cartão de escolha, não oferece "Ver as etapas (0)"', () => {
    const record = bootResponseSchema.parse(bootProject).boot;
    render(
      <BootResultCard record={{ ...record, steps: [] }} onOpen={vi.fn()} onChoose={vi.fn()} onDismiss={vi.fn()} />
    );

    expect(screen.queryByText(/Ver as etapas/)).not.toBeInTheDocument();
  });
});

describe('BootResultCard · densidade', () => {
  it('mantém o próximo passo à vista e recolhe o detalhe do que foi conferido', () => {
    const record = bootResponseSchema.parse(bootProject).boot;
    render(<BootResultCard record={record} onOpen={vi.fn()} onChoose={vi.fn()} onDismiss={vi.fn()} />);

    expect(screen.getByText(/Próximo passo:/)).toBeInTheDocument();
    expect(screen.getByText('Ver o que foi conferido e alterado')).toBeInTheDocument();
    const details = screen.getByText('Ver o que foi conferido e alterado').closest('details');
    expect(details).not.toHaveAttribute('open');
  });

  it('mostra a amplificação de contexto quando o resultado traz selection', () => {
    const record = bootResponseSchema.parse(bootProject).boot;
    record.result!.selection = [
      { piece: 'identity', state: 'used', reason: null, itemCount: 1, omittedCount: 0 },
      { piece: 'harness', state: 'skipped', reason: 'budget: orçamento', itemCount: 0, omittedCount: 1 }
    ];
    render(<BootResultCard record={record} onOpen={vi.fn()} onChoose={vi.fn()} onDismiss={vi.fn()} />);

    expect(screen.getByText('Como o Spock amplificou o contexto')).toBeInTheDocument();
  });

  it('destaca Harness ausente e lista anexos sem leitura do arquivo', () => {
    const record = bootResponseSchema.parse(bootProject).boot;
    record.result!.harness = {
      state: 'absent',
      modified: 0,
      missing: 0,
      summary: 'O Harness de Engenharia ainda não foi aplicado neste projeto.'
    };
    record.result!.attachmentRefs = [{ id: 'att-abc', name: 'notas.pdf' }];
    render(<BootResultCard record={record} onOpen={vi.fn()} onChoose={vi.fn()} onDismiss={vi.fn()} />);

    expect(screen.getByText('O Harness de Engenharia ainda não foi aplicado neste projeto.')).toBeInTheDocument();
    expect(screen.getByText('notas.pdf')).toBeInTheDocument();
    expect(screen.getByText(/ainda não lê o conteúdo/)).toBeInTheDocument();
  });

  it('mostra tools, modelo e juízes na amplificação quando o resultado traz observabilidade', () => {
    const record = bootResponseSchema.parse(bootProject).boot;
    record.result!.toolsConsulted = ['boot.context', 'engineering.profile'];
    record.result!.model = { stage: 'skipped', provider: null, modelId: null };
    record.result!.judges = { capabilityId: null, summary: null, notes: [] };
    render(<BootResultCard record={record} onOpen={vi.fn()} onChoose={vi.fn()} onDismiss={vi.fn()} />);

    expect(screen.getByText('Como o Spock amplificou o contexto')).toBeInTheDocument();
    expect(screen.getByText('boot.context, engineering.profile')).toBeInTheDocument();
    expect(screen.getByText(/id do modelo: sem dado/)).toBeInTheDocument();
    expect(screen.getByText(/sem dado \(nenhuma revisão quality\.review_\* neste Boot\)/)).toBeInTheDocument();
  });

  it('mostra o checklist do brief e mantém o CTA de rota', () => {
    const record = bootResponseSchema.parse(bootProject).boot;
    record.result!.outcome = 'handoff';
    record.result!.route = '/pedido';
    record.result!.routeLabel = 'Abrir Pedido de engenharia';
    const brief = {
      capability: 'agent.task_brief' as const,
      outcome: 'prepared' as const,
      kind: 'feature' as const,
      risk: 'medium' as const,
      signals: ['kind:feature'],
      context: { tool: 'spock_context_bootstrap', intent: 'development' as const, focus: null, evidence: [] },
      constraints: [],
      plan: {
        steps: [
          {
            id: 'context',
            tool: 'spock_context_bootstrap',
            when: 'start' as const,
            why: 'Começar pelo pacote do projeto.',
            args: {}
          },
          {
            id: 'review',
            tool: 'spock_review_changes',
            when: 'before_done' as const,
            why: 'Revisar o que mudou.',
            args: {}
          }
        ],
        required: ['review'],
        optional: ['context']
      },
      approvals: [],
      limitations: ['[NO_EVIDENCE] Nada no índice.']
    };
    const onOpen = vi.fn();
    render(<BootResultCard record={record} brief={brief} onOpen={onOpen} onChoose={vi.fn()} onDismiss={vi.fn()} />);

    expect(screen.getByText('Checklist do pedido')).toBeInTheDocument();
    expect(screen.getByText(/Tipo funcionalidade, risco médio/)).toBeInTheDocument();
    expect(screen.getByText('context')).toBeInTheDocument();
    expect(screen.getByText('review')).toBeInTheDocument();
    expect(screen.getByText(/Limitações do brief/)).toBeInTheDocument();
    screen.getByRole('button', { name: 'Abrir Pedido de engenharia' }).click();
    expect(onOpen).toHaveBeenCalledWith('/pedido');
  });
});
