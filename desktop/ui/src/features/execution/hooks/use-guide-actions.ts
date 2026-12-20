import { openExternalLink } from '@/shared/api';
import { handoffState, pathTo } from '@/shared/routing';
import type { AgentActivity, TaskPullRequest } from '@/shared/schema';
import type { RememberedRequest } from '@/shared/utils';
import { useNavigate } from 'react-router';

import { APPROVAL_ANCHOR, HANDOFF_ANCHOR, READINESS_ANCHOR, RESULT_ANCHOR } from '../domain/execution-anchors';
import type { ExecutionTab } from '../domain/execution-layout';
import type { GuideActionId } from '../domain/run-guide';

type Params = {
  request: RememberedRequest | null;
  handoffOpen: boolean;
  onOpenHandoff: () => void;
  onOpenPullRequest: () => void;
  setTab: (tab: ExecutionTab) => void;
  goToSummary: (anchor: string) => void;
  leaveAndReturn: (to: string) => void;
  search: () => Promise<void>;
  pullRequest: TaskPullRequest | null;
  /** O PR que o motor achou pela branch quando o Spock ainda não o sincronizou. */
  agentPullRequest: AgentActivity['pullRequest'] | null;
};

/** Liga cada botão do painel de cima ao gesto certo; todos acontecem no Resumo, e quem está em outra aba volta para ver o efeito. */
export function useGuideActions({
  request,
  handoffOpen,
  onOpenHandoff,
  onOpenPullRequest,
  setTab,
  goToSummary,
  leaveAndReturn,
  search,
  pullRequest,
  agentPullRequest
}: Params) {
  const navigate = useNavigate();

  return (action: GuideActionId) => {
    setTab('summary');
    switch (action) {
      case 'implement':
      case 'show-handoff':
        return handoffOpen ? goToSummary(HANDOFF_ANCHOR) : onOpenHandoff();
      case 'answer-questions':
        return goToSummary(READINESS_ANCHOR);
      case 'check-delivery':
        return leaveAndReturn(pathTo('quality'));
      case 'find-pr':
        return void search();
      case 'open-pr':
        return pullRequest || agentPullRequest?.url
          ? void openExternalLink(pullRequest?.url ?? agentPullRequest?.url ?? '')
          : undefined;
      case 'see-pr':
        return onOpenPullRequest();
      case 'jump-approval':
        return goToSummary(APPROVAL_ANCHOR);
      case 'see-result':
        return goToSummary(RESULT_ANCHOR);
      case 'configure-model':
        // Configurar um modelo não pode custar o lugar: a barra de retorno leva de volta a esta execução.
        return leaveAndReturn(pathTo('connectionsModels'));
      case 'new-request':
        return navigate(pathTo('engineeringRequest'));
      default:
        // Refazer e tentar de novo levam o texto do pedido, quando ele ainda está à mão: a pessoa não reescreve nada.
        return navigate(pathTo('engineeringRequest'), request ? { state: handoffState(request.goal) } : undefined);
    }
  };
}
