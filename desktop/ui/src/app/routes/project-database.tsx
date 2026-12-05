import { DatabasePage } from '@/features/database';
import { useProjectSelectionContext } from '@/features/project-selection';
import { tauriEngineClient } from '@/shared/api';

export default function ProjectDatabase() {
  const { selected } = useProjectSelectionContext();
  return <DatabasePage client={tauriEngineClient} project={selected} />;
}
