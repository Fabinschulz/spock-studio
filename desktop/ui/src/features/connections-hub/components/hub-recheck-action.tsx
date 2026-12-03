import { Button } from '@mariliz/ui-kit';

import type { RecheckProgress } from '../hooks/use-connections-hub';

interface HubRecheckActionProps {
  busy: boolean;
  progress: RecheckProgress | null;
  onRecheckAll: () => void;
}

/** Única ação do cabeçalho do hub: conferir o que já está conectado. */
export function HubRecheckAction({ busy, progress, onRecheckAll }: HubRecheckActionProps) {
  return (
    <Button type="button" variant="outlined" size="small" disabled={busy} onClick={onRecheckAll}>
      {progress ? `Conferindo ${progress.done} de ${progress.total}…` : 'Conferir todas'}
    </Button>
  );
}
