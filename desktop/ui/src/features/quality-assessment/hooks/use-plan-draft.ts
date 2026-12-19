import type { PlanDocument, PlanProblem, StoredPlan } from '@/shared/schema';
import { useState } from 'react';

import { samePlan } from '../domain/plan-draft';

/**
 * O rascunho do plano: o que a pessoa editou sobre o plano guardado. Vale só para a impressão de que partiu: uma releitura que
 * troca a impressão o descarta, e os problemas que o motor apontou somem junto com qualquer edição.
 */
export function usePlanDraft(storedPlan: StoredPlan | null) {
  const [edited, setEdited] = useState<{ base: string | null; plan: PlanDocument } | null>(null);
  const [problems, setProblems] = useState<PlanProblem[]>([]);
  const storedHash = storedPlan?.hash ?? null;
  const draft = edited && edited.base === storedHash ? edited.plan : (storedPlan?.plan ?? null);
  const dirty = draft !== null && (storedPlan === null || !samePlan(draft, storedPlan.plan));

  const replace = (plan: PlanDocument) => {
    setEdited({ base: storedHash, plan });
    setProblems([]);
  };

  return {
    draft,
    dirty,
    problems,
    setProblems,
    replace,
    edit: (change: (plan: PlanDocument) => PlanDocument) => {
      if (draft) replace(change(draft));
    },
    discard: () => {
      setEdited(null);
      setProblems([]);
    }
  };
}
