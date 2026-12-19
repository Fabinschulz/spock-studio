import engineeringSeries from '@contracts/fixtures/engineering/knowledge-series.json';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';

import { AppProviders } from '@/shared/components';
import { knowledgeSeriesSchema } from '@/shared/schema';

import { buildEvolution, WHOLE_PERIOD } from '../../../domain/brain/brain-series';
import { BrainEvolution } from '../../../components/brain/brain-evolution';

const series = knowledgeSeriesSchema.parse(engineeringSeries);

const evolution = (value = series) =>
  buildEvolution({
    series: value,
    milestones: [],
    period: WHOLE_PERIOD,
    moduleAllowed: null,
    categoryAllowed: null,
    labelOf: (id) => id
  });

// O seletor de período é o InputField, que usa o tema do kit.
const view = (overrides: Partial<React.ComponentProps<typeof BrainEvolution>> = {}) => (
  <AppProviders>
    <BrainEvolution
      evolution={evolution()}
      notes={[]}
      period={WHOLE_PERIOD}
      onPeriod={vi.fn()}
      selectable={() => true}
      selectedModuleId={null}
      onSelectModule={vi.fn()}
      onViewInMap={vi.fn()}
      {...overrides}
    />
  </AppProviders>
);

describe('BrainEvolution · Ver no mapa', () => {
  it('leva o período mostrado ao mapa', async () => {
    const onViewInMap = vi.fn();
    render(view({ onViewInMap }));

    await userEvent.click(screen.getByRole('button', { name: 'Ver no mapa' }));

    expect(onViewInMap).toHaveBeenCalledTimes(1);
  });

  it('não se oferece sem mapa desenhado nem sem commits para destacar', () => {
    const { rerender } = render(view({ onViewInMap: undefined }));
    expect(screen.queryByRole('button', { name: 'Ver no mapa' })).toBeNull();

    rerender(view({ evolution: evolution({ ...series, state: 'notIndexed', commits: 0, project: [], modules: [] }) }));
    expect(screen.queryByRole('button', { name: 'Ver no mapa' })).toBeNull();
  });
});
