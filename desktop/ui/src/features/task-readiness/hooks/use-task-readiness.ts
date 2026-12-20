import type { EngineClient } from '@/shared/api';
import { useAction, useAsyncResource } from '@/shared/hooks';
import type { TaskReadinessView } from '@/shared/schema';
import { useCallback, useState } from 'react';

import {
  answerQuestion,
  dismissQuestion,
  evaluateReadiness,
  readReadiness,
  type ReadinessAnswerInput
} from '../service/task-readiness-api';

/**
 * Lê a última avaliação e guarda o que cada ação devolve: a resposta do motor já é a visão nova, então a tela não precisa reler. `reload` relê a gravada;
 * `evaluate` relê o ticket e avalia de novo.
 */
export function useTaskReadiness(client: EngineClient, projectId: string, taskKey: string, onChanged?: () => void) {
  const load = useCallback(() => readReadiness(client, projectId, taskKey), [client, projectId, taskKey]);
  const resource = useAsyncResource(load, { keepPrevious: true });
  const [latest, setLatest] = useState<TaskReadinessView | null>(null);
  const action = useAction(() => onChanged?.());

  const view = latest ?? (resource.status === 'ready' ? resource.value : null);

  const keep = (next: TaskReadinessView) => {
    setLatest(next);
    return next;
  };

  return {
    resource,
    view,
    reload: () => {
      setLatest(null);
      resource.reload();
    },
    /** Quem faz uma ação por fora (o registro no ticket) entrega aqui a visão nova que o motor devolveu. */
    adopt: keep,
    busy: action.busy,
    error: action.error,
    notice: action.notice,
    evaluate: (withModel: boolean) =>
      action.run(
        () => evaluateReadiness(client, projectId, taskKey, withModel).then(keep),
        'Não consegui avaliar a tarefa.',
        {
          success: (next) => (next.reason ? null : 'Tarefa avaliada.')
        }
      ),
    answer: (input: ReadinessAnswerInput) =>
      action.run(
        () => answerQuestion(client, projectId, taskKey, input).then(keep),
        'Não consegui registrar a resposta.',
        {
          success: (next) => answerNotice(next, input.questionId)
        }
      ),
    dismiss: (questionId: string, reason: string, who?: string) =>
      action.run(
        () => dismissQuestion(client, projectId, taskKey, questionId, reason, who).then(keep),
        'Não consegui dispensar a pergunta.',
        {
          success: () => 'Pergunta dispensada. O motivo ficou registrado.'
        }
      )
  };
}

/** A resposta só conta quando passa na conferência; dizer isso na hora evita a pessoa achar que resolveu. */
function answerNotice(view: TaskReadinessView, questionId: string): string {
  const question = view.round?.questions.find((item) => item.id === questionId);
  const last = question?.answers.at(-1);
  if (last && !last.valid) return last.note ?? 'A resposta não conta: complemente com a informação pedida.';
  if (question?.status === 'open') return last?.note ?? 'Resposta registrada, mas ainda falta informação.';
  const followUp = view.round?.questions.find((item) => item.parentId === questionId && item.status === 'open');
  if (followUp) return 'Resposta registrada. Ficou faltando um detalhe: veja a nova pergunta logo abaixo.';
  return view.state === 'blocked'
    ? 'Resposta registrada.'
    : 'Resposta registrada. A tarefa está liberada para implementar.';
}
