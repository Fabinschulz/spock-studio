import { errorMessage, type EngineClient } from '@/shared/api';
import { useState } from 'react';

import { alwaysAllowKinds, offersAlwaysAllow, pendingApproval, type RunView } from '../domain/run-timeline';
import { addAlwaysAllowRule, resumeWorkflow } from '../service/execution-api';

const RULE_FAILED =
  'Não foi possível criar a regra "sempre permitir". A execução continua pausada: tente de novo ou desmarque a opção para aprovar só desta vez.';

/**
 * Nada vem marcado, porque executar uma ação é uma escolha explícita; só entram na decisão as ações que o motor propôs.
 * O mesmo vale para "sempre permitir": começa desligado em cada pausa e só vale junto de uma ação marcada para executar.
 */
export function useApproval(
  client: EngineClient,
  runId: string,
  view: RunView | null,
  refresh: () => Promise<void>,
  setError: (message: string | null) => void
) {
  const [busy, setBusy] = useState(false);
  const [chosen, setChosen] = useState<readonly string[]>([]);
  // A aprovação para a qual a opção foi ligada: outra pausa começa desligada, sem efeito para limpar.
  const [allowedFor, setAllowedFor] = useState<string | null>(null);

  const pending = view ? pendingApproval(view.events) : null;
  const offersRule = offersAlwaysAllow(pending);
  const ruleKinds = alwaysAllowKinds(pending, chosen);
  // Sem nenhuma ação marcada a opção fica apagada, e a regra não é criada mesmo que tenha sido ligada antes.
  const alwaysAllow = pending !== null && allowedFor === pending.approvalId && ruleKinds.length > 0;

  const toggle = (id: string) =>
    setChosen((current) => (current.includes(id) ? current.filter((item) => item !== id) : [...current, id]));

  const toggleAlwaysAllow = () =>
    setAllowedFor((current) => (pending && current !== pending.approvalId ? pending.approvalId : null));

  const approve = async () => {
    if (!view) return;
    setBusy(true);
    setError(null);
    let ruleCreated = false;
    try {
      const actionIds = pending ? chosen.filter((id) => pending.actions.some((action) => action.id === id)) : [];
      // A regra nasce antes de retomar, porque decidir a pausa a fecha. Se falhar, a execução fica pausada e o erro diz o
      // que fazer, em vez de aprovar calado sem a regra que a pessoa pediu.
      if (pending && alwaysAllow) {
        try {
          for (const kind of ruleKinds)
            await addAlwaysAllowRule(client, view.snapshot.projectId, runId, pending.approvalId, kind);
        } catch (cause) {
          setError(`${RULE_FAILED} ${errorMessage(cause, '')}`.trim());
          return;
        }
        ruleCreated = true;
      }
      await resumeWorkflow(
        client,
        view.snapshot.projectId,
        runId,
        pending ? { approvalId: pending.approvalId, actionIds } : undefined
      );
      await refresh();
    } catch (cause) {
      const failure = errorMessage(cause, 'Não foi possível retomar a execução.');
      setError(ruleCreated ? `${failure} A regra "sempre permitir" já foi criada.` : failure);
    } finally {
      setBusy(false);
    }
  };

  return {
    busy,
    chosen,
    toggle,
    approve,
    offersRule,
    ruleEnabled: ruleKinds.length > 0,
    alwaysAllow,
    toggleAlwaysAllow
  };
}
