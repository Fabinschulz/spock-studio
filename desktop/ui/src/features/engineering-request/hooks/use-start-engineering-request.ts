import type { EngineClient } from '@/shared/api';
import { errorMessage } from '@/shared/api';
import { cycleKeyOf, openCycleTask } from '@/features/pipeline-task';
import { executionPath } from '@/shared/routing';
import { rememberRunRequest } from '@/shared/utils';
import { useCallback, useState } from 'react';
import { useNavigate } from 'react-router';

import type { EngineeringRequestFormValues } from '../domain/form-schema';
import { toWorkflowStartInput } from '../domain/form-schema';
import { startWorkflow } from '../service/workflow-api';

/** O pedido que acabou de começar: quem o acompanha na própria tela recebe isto em vez de ser levado à execução. */
export interface StartedRequest {
  runId: string;
  /** A chave da tarefa do ciclo, quando o objetivo a cita. */
  cycleKey: string | null;
}

export function useStartEngineeringRequest(
  client: EngineClient,
  projectId: string,
  onStarted?: (started: StartedRequest) => void,
  /** O Boot que preparou o pedido, quando veio de um: vai ao diário da execução e ao rastro da tarefa. */
  bootId?: string
) {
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
          input: { ...toWorkflowStartInput(values), ...(bootId ? { bootId } : {}) }
        });
        rememberRunRequest(runId, {
          goal: values.goal.trim(),
          impact: values.impact,
          requiresApproval: values.requiresApproval,
          useModel: values.useModel,
          ...(values.taskType ? { taskType: values.taskType } : {})
        });
        // A tarefa do ciclo nasce com o pedido; se falhar, o pedido segue sem ela.
        await openCycleTask(client, projectId, values.goal, runId, bootId);
        if (onStarted) onStarted({ runId, cycleKey: cycleKeyOf(values.goal) });
        else navigate(executionPath(runId));
      } catch (cause) {
        setError(errorMessage(cause, 'Não foi possível iniciar o pedido.'));
        setBusy(false);
      }
    },
    [bootId, client, navigate, onStarted, projectId]
  );

  return { submit, busy, error };
}
