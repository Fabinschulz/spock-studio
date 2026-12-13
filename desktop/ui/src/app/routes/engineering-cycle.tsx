import { EngineeringCyclePage } from '@/features/engineering-cycle';
import { useProjectSelectionContext } from '@/features/project-selection';
import { tauriEngineClient } from '@/shared/api';
import { useParams } from 'react-router';

export default function EngineeringCycle() {
  const { selected } = useProjectSelectionContext();
  const { key = null } = useParams();
  return <EngineeringCyclePage client={tauriEngineClient} project={selected} taskKey={key} />;
}
