import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { BootObservabilitySummary } from './boot-observability-summary';

describe('BootObservabilitySummary', () => {
  it('não renderiza sem tools nem modelo (Boot antigo)', () => {
    const { container } = render(<BootObservabilitySummary />);
    expect(container).toBeEmptyDOMElement();
  });

  it('diz honestamente quando não há consultas nem id de modelo', () => {
    render(
      <BootObservabilitySummary
        toolsConsulted={[]}
        model={{ stage: 'skipped', provider: null, modelId: null }}
      />
    );

    expect(screen.getByText('nenhuma consulta registrada')).toBeInTheDocument();
    expect(screen.getByText(/não chamado \(léxico bastou\)/)).toBeInTheDocument();
    expect(screen.getByText(/provedor: sem dado nesta sessão/)).toBeInTheDocument();
    expect(screen.getByText(/id do modelo: sem dado/)).toBeInTheDocument();
  });

  it('lista as consultas e o provedor quando existem', () => {
    render(
      <BootObservabilitySummary
        toolsConsulted={['boot.context', 'engineering.profile']}
        model={{ stage: 'used', provider: 'openai', modelId: 'gpt-4o-mini' }}
      />
    );

    expect(screen.getByText('boot.context, engineering.profile')).toBeInTheDocument();
    expect(screen.getByText(/usou no reconhecimento/)).toBeInTheDocument();
    expect(screen.getByText(/provedor configurado: openai/)).toBeInTheDocument();
    expect(screen.getByText(/id: gpt-4o-mini/)).toBeInTheDocument();
  });
});
