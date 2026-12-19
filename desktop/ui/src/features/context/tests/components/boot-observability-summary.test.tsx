import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { BootObservabilitySummary } from '../../components/boot-observability-summary';

describe('BootObservabilitySummary', () => {
  it('não renderiza sem tools, modelo nem juízes (Boot antigo)', () => {
    const { container } = render(<BootObservabilitySummary />);
    expect(container).toBeEmptyDOMElement();
  });

  it('diz honestamente quando não há consultas, id de modelo nem revisão', () => {
    render(
      <BootObservabilitySummary
        toolsConsulted={[]}
        model={{ stage: 'skipped', provider: null, modelId: null }}
        judges={{ capabilityId: null, summary: null, notes: [] }}
      />
    );

    expect(screen.getByText('nenhuma consulta registrada')).toBeInTheDocument();
    expect(screen.getByText(/não chamado \(léxico bastou\)/)).toBeInTheDocument();
    expect(screen.getByText(/provedor: sem dado nesta sessão/)).toBeInTheDocument();
    expect(screen.getByText(/id do modelo: sem dado/)).toBeInTheDocument();
    expect(screen.getByText(/sem dado \(nenhuma revisão quality\.review_\* neste Boot\)/)).toBeInTheDocument();
  });

  it('lista as consultas, o provedor e o parecer dos juízes quando existem', () => {
    render(
      <BootObservabilitySummary
        toolsConsulted={['boot.context', 'quality.review.start']}
        model={{ stage: 'used', provider: 'openai', modelId: 'gpt-4o-mini' }}
        judges={{
          capabilityId: 'quality.review_changes',
          summary: 'Revisão concluída: nenhum problema encontrado pelas verificações determinísticas.',
          notes: ['Não rodaram: Conformidade.']
        }}
      />
    );

    expect(screen.getByText('boot.context, quality.review.start')).toBeInTheDocument();
    expect(screen.getByText(/usou no reconhecimento/)).toBeInTheDocument();
    expect(screen.getByText(/provedor configurado: openai/)).toBeInTheDocument();
    expect(screen.getByText(/id: gpt-4o-mini/)).toBeInTheDocument();
    expect(screen.getByText(/via quality\.review_changes/)).toBeInTheDocument();
    expect(screen.getByText(/nenhum problema encontrado/)).toBeInTheDocument();
    expect(screen.getByText(/Não rodaram: Conformidade\./)).toBeInTheDocument();
  });
});
