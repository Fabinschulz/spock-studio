import { useProjectSelectionContext } from '@/features/project-selection';
import { UsagePage } from '@/features/usage';
import { tauriEngineClient } from '@/shared/api';

export default function Usage() {
  const { selected } = useProjectSelectionContext();
  return <UsagePage client={tauriEngineClient} project={selected} />;
}
