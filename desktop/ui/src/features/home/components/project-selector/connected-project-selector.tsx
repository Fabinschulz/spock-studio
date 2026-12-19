import { useProjectSelectionContext } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { useNavigate } from 'react-router';

import type { HomeWorkspaceFacts } from '../home-header/home-header';
import { SETUP_STEPS } from '../../domain/setup-checklist-steps';
import { ProjectSelector } from './project-selector';

interface ConnectedProjectSelectorProps {
  client: EngineClient;
  facts: HomeWorkspaceFacts | null;
  connectionsAttention: number;
}

/** O seletor ligado ao projeto escolhido do app: abrir um leva à preparação; trocar abre a troca de projeto. */
export function ConnectedProjectSelector({ client, facts, connectionsAttention }: ConnectedProjectSelectorProps) {
  const navigate = useNavigate();
  const { selected, recents, pick, setSwitcherOpen } = useProjectSelectionContext();

  const pickAndConfigure = async () => {
    if (await pick()) navigate(SETUP_STEPS[0]!.to);
  };
  const switchProject = () => {
    if (recents.length > 0) setSwitcherOpen(true);
    else void pickAndConfigure();
  };

  return (
    <ProjectSelector
      client={client}
      projectId={selected?.projectId ?? null}
      projectName={selected?.displayName ?? null}
      facts={facts}
      connectionsAttention={connectionsAttention}
      onOpen={() => void pickAndConfigure()}
      onSwitch={switchProject}
    />
  );
}
