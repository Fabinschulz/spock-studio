import type { EngineClient } from '@/shared/api';
import { errorMessage } from '@/shared/api';
import { openCycleTask } from '@/features/pipeline-task';
import { executionPath } from '@/shared/routing';
import { rememberRunRequest } from '@/shared/utils';
import { useCallback, useState } from 'react';
import { useNavigate } from 'react-router';

import type { EngineeringRequestFormValues } from '../domain/form-schema';
import { toWorkflowStartInput } from '../domain/form-schema';
import { startWorkflow } from '../service/workflow-api';

export function useStartEngineeringRequest(client: EngineClient, projectId: string) {
  const navigate = useNavigate();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const submit = useCallback(
    async (values: EngineeringRequestFormValues) => {
      setBusy(true);
      setError(null);
      try {
        const { runId } = await startWorkflow(client, {
          projectId,
          input: toWorkflowStartInput(values)
        });
        rememberRunRequest(runId, {
          goal: values.goal.trim(),
          impact: values.impact,
          requiresApproval: values.requiresApproval,
          useModel: values.useModel,
          ...(values.taskType ? { taskType: values.taskType } : {})
        });
        // A tarefa do ciclo nasce com o pedido; se falhar, o pedido segue sem ela.
        await openCycleTask(client, projectId, values.goal, runId);
        navigate(executionPath(runId));
      } catch (cause) {
        setError(errorMessage(cause, 'Não foi possível iniciar o pedido.'));
        setBusy(false);
      }
    },
    [client, navigate, projectId]
  );

  return { submit, busy, error };
}
