import { AgentsIdePage } from '@/features/agents';
import { useProjectSelectionContext } from '@/features/project-selection';
import { tauriEngineClient } from '@/shared/api';

export default function AgentsIde() {
  const { selected } = useProjectSelectionContext();
  return <AgentsIdePage client={tauriEngineClient} project={selected} />;
}
