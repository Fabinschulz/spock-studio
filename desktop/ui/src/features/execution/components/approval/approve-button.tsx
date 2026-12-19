import { Button } from '@mariliz/ui-kit';

export function ApproveButton({
  busy,
  hasActions,
  chosenCount,
  alwaysAllow,
  onApprove
}: {
  busy: boolean;
  hasActions: boolean;
  chosenCount: number;
  alwaysAllow: boolean;
  onApprove: () => void;
}) {
  return (
    <Button type="button" onClick={onApprove} disabled={busy}>
      {label(busy, hasActions, chosenCount, alwaysAllow)}
    </Button>
  );
}

function label(busy: boolean, hasActions: boolean, chosenCount: number, alwaysAllow: boolean): string {
  if (busy) return 'Retomando…';
  if (!hasActions) return 'Aprovar';
  if (chosenCount === 0) return 'Aprovar sem executar ações';
  return alwaysAllow ? 'Aprovar, executar e sempre permitir' : 'Aprovar e executar as ações marcadas';
}
