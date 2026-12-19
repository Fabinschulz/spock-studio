import type { RunView } from '../../domain/run';

export interface RunStepProps {
  run: RunView;
  onCancel: () => Promise<void> | void;
  onBack: () => void;
}
