import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { ExecutionGlance } from '../../../components/activity/execution-glance';

describe('ExecutionGlance', () => {
  it('sem contagem de uso do modelo, o valor é "Sem dado" no singular, e não zero', () => {
    render(<ExecutionGlance counts={{ stages: 2, timeline: 5, evidence: 1, modelCalls: null, tokens: null }} />);

    expect(screen.getByText('Sem dado')).toBeInTheDocument();
    expect(screen.queryByText('Sem dados')).not.toBeInTheDocument();
  });

  it('com chamadas contadas, mostra o número e os tokens', () => {
    render(<ExecutionGlance counts={{ stages: 2, timeline: 5, evidence: 1, modelCalls: 3, tokens: 900 }} />);

    expect(screen.getByText('900 tokens')).toBeInTheDocument();
    expect(screen.queryByText('Sem dado')).not.toBeInTheDocument();
  });
});
