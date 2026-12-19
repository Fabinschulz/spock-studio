import { EmptyState } from '@/shared/components';
import type { DecisionSummary } from '@/shared/schema';
import { useState } from 'react';

import {
  filterDecisions,
  hasDecisionFilters,
  NO_DECISION_FILTERS,
  type DecisionFilters
} from '../../domain/decision-filters';
import { DecisionTable } from './decision-table';
import { DecisionToolbar } from './decision-toolbar';

/** As decisões do projeto em tabela, com filtro de origem e de período. `now` renova quando a pessoa lê de novo. */
export function DecisionList({ decisions, now }: { decisions: readonly DecisionSummary[]; now: number }) {
  const [filters, setFilters] = useState<DecisionFilters>(NO_DECISION_FILTERS);
  const matching = filterDecisions(decisions, filters, now);

  return (
    <>
      <DecisionToolbar
        decisions={decisions}
        filters={filters}
        now={now}
        shown={matching.length}
        onChange={setFilters}
      />
      {matching.length === 0 ? (
        <EmptyState>
          Nenhuma decisão com estes filtros.
          {hasDecisionFilters(filters) ? ' Remova um filtro acima para ver mais.' : ''}
        </EmptyState>
      ) : (
        <DecisionTable decisions={matching} />
      )}
    </>
  );
}
