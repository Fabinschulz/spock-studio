import analyzeFixture from '@contracts/fixtures/golden/planning-analyze.json';
import { render, waitFor } from '@testing-library/react';
import { StrictMode } from 'react';
import { describe, expect, it, vi } from 'vitest';

import { planningOutcomeResultSchema, type OpenWorkItem } from '@/shared/schema';

import type { PlanningApi } from '../../service/planning-api';
import { useTaskPlan, type TaskPlanState } from '../../hooks/use-task-plan';

const outcome = planningOutcomeResultSchema.parse(analyzeFixture);
const NONE: readonly OpenWorkItem[] = [];

function mount(api: PlanningApi, strict: boolean) {
  const seen: { state: TaskPlanState | null } = { state: null };
  function Probe() {
    seen.state = useTaskPlan(api, 'p-1', NONE).state;
    return null;
  }
  render(
    strict ? (
      <StrictMode>
        <Probe />
      </StrictMode>
    ) : (
      <Probe />
    )
  );
  return seen;
}

describe('useTaskPlan', () => {
  it('a análise repetida pelo efeito montado de novo não diz que a versão criada aqui já existia', async () => {
    const analyze = vi
      .fn()
      .mockResolvedValueOnce({ ...outcome, created: true })
      .mockResolvedValue({ ...outcome, created: false });
    const seen = mount({ analyze } as unknown as PlanningApi, true);

    await waitFor(() => expect(seen.state).toMatchObject({ status: 'ready', created: true }));
    expect(analyze).toHaveBeenCalledTimes(2);
  });

  it('versão que já existia antes desta tela continua dita como existente', async () => {
    const analyze = vi.fn().mockResolvedValue({ ...outcome, created: false });
    const seen = mount({ analyze } as unknown as PlanningApi, false);

    await waitFor(() => expect(seen.state?.status).toBe('ready'));
    expect(seen.state).toMatchObject({ created: false });
  });
});
