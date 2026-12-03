import { useProjectSelectionContext } from '@/features/project-selection';
import { RoutinesPage } from '@/features/routines';
import { tauriEngineClient } from '@/shared/api';

export default function Routines() {
  const { selected } = useProjectSelectionContext();
  return <RoutinesPage client={tauriEngineClient} project={selected} />;
}
