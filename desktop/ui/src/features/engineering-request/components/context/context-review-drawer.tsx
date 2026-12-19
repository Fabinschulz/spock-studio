import { Drawer } from '@mariliz/ui-kit';

import type { ContextReviewState } from '../../hooks/use-context-review';
import { ContextReviewPanel } from './context-review-panel';

interface ContextReviewDrawerProps {
  open: boolean;
  onClose: () => void;
  state: ContextReviewState;
}

/** A prévia do que iria ao modelo, numa gaveta: a página não cresce nem perde o lugar do formulário. */
export function ContextReviewDrawer({ open, onClose, state }: ContextReviewDrawerProps) {
  return (
    <Drawer
      anchor="right"
      open={open}
      onClose={onClose}
      title="O que será enviado"
      description="Prévia: nada foi iniciado nem enviado."
      closeLabel="Fechar a prévia"
    >
      <ContextReviewPanel state={state} />
    </Drawer>
  );
}
