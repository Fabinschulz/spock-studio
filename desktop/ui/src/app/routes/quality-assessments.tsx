import { useProjectSelectionContext } from '@/features/project-selection';
import { AssessmentsPage } from '@/features/quality-assessment';
import { tauriEngineClient } from '@/shared/api';

export default function QualityAssessments() {
  const { selected } = useProjectSelectionContext();
  return <AssessmentsPage client={tauriEngineClient} project={selected} />;
}
