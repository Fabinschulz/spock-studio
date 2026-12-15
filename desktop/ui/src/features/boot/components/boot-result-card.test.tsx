import { render, screen, within } from '@testing-library/react';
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

  it('nao embute amplificacao de contexto: isso fica no BootContextPanel', () => {
    const record = bootResponseSchema.parse(bootProject).boot;
    record.result!.selection = [{ piece: 'identity', state: 'used', reason: null, itemCount: 1, omittedCount: 0 }];
    record.result!.toolsConsulted = ['boot.context'];
    render(<BootResultCard record={record} onOpen={vi.fn()} onChoose={vi.fn()} onDismiss={vi.fn()} />);

    expect(screen.queryByText('Como o Spock amplificou o contexto')).not.toBeInTheDocument();
    expect(screen.queryByText('boot.context')).not.toBeInTheDocument();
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

describe('BootResultCard · avaliação incompleta', () => {
  const review = { capabilityId: 'quality.review_changes', summary: 'Revisão parcial.', notes: [] };
  const missing = 'Avaliação incompleta. Não rodaram: Conformidade, Requisitos.';

  it('revisão sem todos os juízes avisa à vista, fora do detalhe recolhido', () => {
    const record = bootResponseSchema.parse(bootProject).boot;
    record.result!.judges = review;
    record.result!.pending = [missing];

    render(<BootResultCard record={record} onOpen={vi.fn()} onChoose={vi.fn()} onDismiss={vi.fn()} />);

    expect(screen.getByText('Avaliação incompleta')).toBeVisible();
    const line = screen.getByText(missing);
    expect(line.closest('details')).toBeNull();
    expect(screen.getAllByText(missing)).toHaveLength(1);
  });

  it('sem parecer de revisão no pedido, uma linha pendente parecida não vira aviso', () => {
    const record = bootResponseSchema.parse(bootProject).boot;
    record.result!.judges = undefined;
    record.result!.pending = [missing];

    render(<BootResultCard record={record} onOpen={vi.fn()} onChoose={vi.fn()} onDismiss={vi.fn()} />);

    expect(screen.queryByText('Avaliação incompleta')).not.toBeInTheDocument();
  });

  it('revisão completa não mostra o aviso', () => {
    const record = bootResponseSchema.parse(bootProject).boot;
    record.result!.judges = review;
    record.result!.pending = [];

    render(<BootResultCard record={record} onOpen={vi.fn()} onChoose={vi.fn()} onDismiss={vi.fn()} />);

    expect(screen.queryByText('Avaliação incompleta')).not.toBeInTheDocument();
  });
});

describe('BootResultCard · quem avaliou', () => {
  const judges = {
    capabilityId: 'quality.review_changes',
    summary: 'Revisão parcial.',
    notes: [],
    verdicts: [
      { id: 'requirements', name: 'Requisitos', verdict: 'approved' as const },
      { id: 'model', name: 'Revisão por modelo de IA', verdict: 'not_run' as const },
      { id: 'supply', name: 'Dependências', verdict: 'approved_with_warnings' as const }
    ]
  };

  it('mostra o veredito de cada juiz à vista, na ordem do motor', () => {
    const record = bootResponseSchema.parse(bootProject).boot;
    record.result!.judges = judges;

    render(<BootResultCard record={record} onOpen={vi.fn()} onChoose={vi.fn()} onDismiss={vi.fn()} />);

    const list = within(screen.getByRole('region', { name: 'Quem avaliou' })).getAllByRole('listitem');
    expect(list.map((item) => item.textContent)).toEqual([
      'Requisitosaprovou',
      'Revisão por modelo de IAnão rodou',
      'Dependênciasaprovou com ressalvas'
    ]);
    expect(screen.getByText('Quem avaliou').closest('details')).toBeNull();
  });

  it('sem vereditos (revisão antiga ou outro pedido), não mostra a seção', () => {
    const record = bootResponseSchema.parse(bootProject).boot;
    record.result!.judges = { capabilityId: 'quality.review_changes', summary: 'x', notes: [] };

    render(<BootResultCard record={record} onOpen={vi.fn()} onChoose={vi.fn()} onDismiss={vi.fn()} />);

    expect(screen.queryByText('Quem avaliou')).not.toBeInTheDocument();
  });
});
