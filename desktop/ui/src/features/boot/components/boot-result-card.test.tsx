import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';

import bootHandoff from '@contracts/fixtures/boot/start-handoff.json';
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

  it('avisa do ambiente por preparar, sem o nome interno, e lista anexos sem leitura do arquivo', () => {
    const record = bootResponseSchema.parse(bootProject).boot;
    record.result!.harness = {
      state: 'absent',
      modified: 0,
      missing: 0,
      summary: 'O Harness de Engenharia ainda não foi aplicado neste projeto.'
    };
    record.result!.attachmentRefs = [{ id: 'att-abc', name: 'notas.pdf' }];
    render(<BootResultCard record={record} onOpen={vi.fn()} onChoose={vi.fn()} onDismiss={vi.fn()} />);

    expect(screen.getByText('Ambiente do projeto')).toBeInTheDocument();
    expect(screen.getByText(/ainda não preparou o ambiente deste projeto/)).toBeInTheDocument();
    // O texto do motor fala de Harness; o aviso usa as palavras de quem usa.
    expect(screen.queryByText('O Harness de Engenharia ainda não foi aplicado neste projeto.')).not.toBeInTheDocument();
    expect(screen.getByText('notas.pdf')).toBeInTheDocument();
    expect(screen.getByText(/ainda não lê o conteúdo/)).toBeInTheDocument();
  });

  it('mostra o plano do pedido com nomes de passo legíveis e mantém o CTA de rota', () => {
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

    expect(screen.getByText('Plano do pedido')).toBeInTheDocument();
    expect(screen.getByText(/Tipo funcionalidade, risco médio/)).toBeInTheDocument();
    expect(screen.getAllByText('Reunir o contexto do projeto').length).toBeGreaterThan(0);
    expect(screen.getAllByText('Revisar as alterações').length).toBeGreaterThan(0);
    expect(screen.getByText(/Limites deste plano/)).toBeInTheDocument();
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

describe('BootResultCard · vocabulário do plano e do ambiente', () => {
  const baseBrief = () => ({
    capability: 'agent.task_brief' as const,
    outcome: 'prepared' as const,
    kind: 'bugfix' as const,
    risk: 'low' as const,
    signals: [],
    context: { tool: 'spock_context_bootstrap', intent: 'development' as const, focus: null, evidence: [] },
    constraints: [],
    plan: {
      steps: [
        {
          id: 'context',
          tool: 'spock_context_bootstrap',
          when: 'start' as const,
          why: 'Carregue o contexto com spock_context_bootstrap.'
        },
        {
          id: 'tests',
          tool: null,
          when: 'before_done' as const,
          why: 'Rode os testes (os comandos estão em project_briefing). O Spock não os roda pelo MCP.'
        },
        { id: 'novo_passo', tool: null, when: 'before_done' as const, why: 'Um passo que o motor passou a trazer.' }
      ],
      required: ['context'],
      optional: [],
      skipped: []
    },
    approvals: [],
    limitations: ['[NO_EVIDENCE] Nada no índice.']
  });

  it('o plano mostra o nome do passo e não o id, nem nomes de ferramenta nem MCP, fora do detalhe', () => {
    const record = bootResponseSchema.parse(bootProject).boot;
    render(
      <BootResultCard
        record={record}
        brief={baseBrief() as never}
        onOpen={vi.fn()}
        onChoose={vi.fn()}
        onDismiss={vi.fn()}
      />
    );

    const plan = screen.getByRole('region', { name: 'Plano do pedido' });
    const visible = within(plan)
      .getAllByRole('listitem')
      .slice(0, 3)
      .map((item) => item.textContent);
    expect(visible[0]).toContain('Reunir o contexto do projeto');
    expect(visible[1]).toContain('Rodar os testes');
    expect(visible[2]).toContain('novo_passo');
    expect(within(plan).getByText('Limites deste plano')).toBeInTheDocument();
    expect(within(plan).getByText('Nada no índice.')).toBeInTheDocument();
    expect(within(plan).queryByText(/NO_EVIDENCE/)).not.toBeInTheDocument();
    // O porquê técnico fica no detalhe recolhido.
    const details = within(plan).getByText('Por que cada passo').closest('details');
    expect(details).not.toHaveAttribute('open');
    expect(details).toHaveTextContent('spock_context_bootstrap');
  });

  it('o ambiente alterado diz quantos arquivos, em palavras de quem usa', () => {
    const record = bootResponseSchema.parse(bootProject).boot;
    record.result!.harness = {
      state: 'drift',
      modified: 2,
      missing: 1,
      summary: 'O Harness está aplicado, mas 3 arquivo(s)…'
    };
    const { rerender } = render(
      <BootResultCard record={record} onOpen={vi.fn()} onChoose={vi.fn()} onDismiss={vi.fn()} />
    );

    expect(screen.getByText(/3 arquivos preparados pelo Spock foi alterado ou está ausente/)).toBeInTheDocument();

    record.result!.harness = { state: 'drift', modified: 1, missing: 0, summary: 'x' };
    rerender(<BootResultCard record={record} onOpen={vi.fn()} onChoose={vi.fn()} onDismiss={vi.fn()} />);
    expect(screen.getByText(/1 arquivo preparado pelo Spock foi alterado ou está ausente/)).toBeInTheDocument();
  });

  it('com o ambiente pronto ou sem dado, não avisa nada', () => {
    const record = bootResponseSchema.parse(bootProject).boot;
    record.result!.harness = { state: 'applied', modified: 0, missing: 0, summary: 'ok' };
    render(<BootResultCard record={record} onOpen={vi.fn()} onChoose={vi.fn()} onDismiss={vi.fn()} />);

    expect(screen.queryByText('Ambiente do projeto')).not.toBeInTheDocument();
  });
});

describe('BootResultCard · preparar e continuar', () => {
  const handoff = () => bootResponseSchema.parse(bootHandoff).boot;

  it('com o ambiente por preparar e quem saiba prepará-lo, oferece preparar e continuar o pedido', async () => {
    const onPrepare = vi.fn();
    render(
      <BootResultCard
        record={handoff()}
        onOpen={vi.fn()}
        onPrepareEnvironment={onPrepare}
        onChoose={vi.fn()}
        onDismiss={vi.fn()}
      />
    );

    expect(screen.getByText(/Prepare agora e o pedido continua de onde parou/)).toBeInTheDocument();
    expect(screen.queryByText(/Use Configurar para prepará-lo/)).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Preparar e continuar' }));
    expect(onPrepare).toHaveBeenCalledTimes(1);
  });

  it('sem quem saiba preparar, o aviso segue mandando para Configurar e não tem o botão', () => {
    render(<BootResultCard record={handoff()} onOpen={vi.fn()} onChoose={vi.fn()} onDismiss={vi.fn()} />);

    expect(screen.getByText(/Use Configurar para prepará-lo/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Preparar e continuar' })).not.toBeInTheDocument();
  });

  it('sem atividade reconhecida não há pedido para retomar, então não oferece o botão', () => {
    const record = handoff();
    record.intent = null;
    render(
      <BootResultCard
        record={record}
        onOpen={vi.fn()}
        onPrepareEnvironment={vi.fn()}
        onChoose={vi.fn()}
        onDismiss={vi.fn()}
      />
    );

    expect(screen.queryByRole('button', { name: 'Preparar e continuar' })).not.toBeInTheDocument();
  });

  it('com o ambiente pronto, não oferece preparar', () => {
    const record = handoff();
    record.result!.harness = { state: 'applied', modified: 0, missing: 0, summary: 'ok' };
    render(
      <BootResultCard
        record={record}
        onOpen={vi.fn()}
        onPrepareEnvironment={vi.fn()}
        onChoose={vi.fn()}
        onDismiss={vi.fn()}
      />
    );

    expect(screen.queryByRole('button', { name: 'Preparar e continuar' })).not.toBeInTheDocument();
  });
});
