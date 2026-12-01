import { useProjectSelectionContext } from '@/features/project-selection';
import { ReviewCenterPage } from '@/features/review-center';
import { tauriEngineClient } from '@/shared/api';

export default function Review() {
  const { selected } = useProjectSelectionContext();
  return <ReviewCenterPage client={tauriEngineClient} project={selected} />;
}
