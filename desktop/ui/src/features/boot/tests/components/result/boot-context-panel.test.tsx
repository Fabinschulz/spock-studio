import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import bootProject from '@contracts/fixtures/boot/project.json';
import { bootResponseSchema, type BootResult, type TaskBrief } from '@/shared/schema';

import { BootContextPanel } from '../../../components/result/boot-context-panel';

describe('BootContextPanel', () => {
  it('nao renderiza sem fontes, observabilidade nem evidencia', () => {
    const record = bootResponseSchema.parse(bootProject).boot;
    const result: BootResult = {
      ...record.result!,
      selection: [],
      toolsConsulted: undefined,
      model: undefined,
      judges: undefined
    };
    const { container } = render(<BootContextPanel result={result} />);
    expect(container).toBeEmptyDOMElement();
  });

  it('mostra fontes, tools, modelo e juizes honestos do BootResult', () => {
    const record = bootResponseSchema.parse(bootProject).boot;
    record.result!.selection = [
      { piece: 'identity', state: 'used', reason: null, itemCount: 1, omittedCount: 0 },
      { piece: 'harness', state: 'skipped', reason: 'budget: orcamento', itemCount: 0, omittedCount: 1 }
    ];
    record.result!.toolsConsulted = ['boot.context', 'engineering.profile'];
    record.result!.model = { stage: 'skipped', provider: null, modelId: null };
    record.result!.judges = { capabilityId: null, summary: null, notes: [] };

    render(<BootContextPanel result={record.result!} />);

    expect(screen.getByLabelText('Contexto deste preparo')).toBeInTheDocument();
    expect(screen.getByText('Fontes de contexto')).toBeInTheDocument();
    expect(screen.getByText(/Identidade: usou/)).toBeInTheDocument();
    expect(screen.getByText('boot.context, engineering.profile')).toBeInTheDocument();
    expect(screen.getByText(/id do modelo: sem dado/)).toBeInTheDocument();
    expect(screen.getByText(/sem dado \(nenhuma revisão quality\.review_\* neste Boot\)/)).toBeInTheDocument();
  });

  it('lista evidencias do brief quando existem', () => {
    const record = bootResponseSchema.parse(bootProject).boot;
    record.result!.toolsConsulted = [];
    const brief = {
      capability: 'agent.task_brief',
      outcome: 'prepared',
      kind: 'feature',
      risk: 'low',
      signals: [],
      context: {
        tool: 'agent.task_brief',
        intent: 'development',
        focus: null,
        evidence: [{ path: 'docs/ROADMAP.md', startLine: 12, heading: 'Centro' }]
      },
      constraints: [],
      plan: { steps: [], required: [], optional: [] },
      approvals: [],
      limitations: []
    } satisfies TaskBrief;

    render(<BootContextPanel result={record.result!} brief={brief} />);

    expect(screen.getByText('Evidencias do indice')).toBeInTheDocument();
    expect(screen.getByText('docs/ROADMAP.md')).toBeInTheDocument();
    expect(screen.getByText(/L12 · Centro/)).toBeInTheDocument();
  });
});
