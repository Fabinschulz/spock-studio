import { AppIcon, IconAction } from '@/shared/components';
import { Drawer } from '@mariliz/ui-kit';
import type { ReactNode } from 'react';

interface HomeHistoryProps {
  open: boolean;
  onOpen: () => void;
  onClose: () => void;
  /** As conversas do projeto e os pedidos anteriores: só são montados enquanto o painel está aberto. */
  children: ReactNode;
}

/** As conversas ficam a um clique, ao lado da conversa aberta, sem tirá-la da tela. */
export function HomeHistory({ open, onOpen, onClose, children }: HomeHistoryProps) {
  return (
    <>
      <IconAction label="Conversas" size="medium" aria-haspopup="dialog" onClick={onOpen}>
        <AppIcon name="history" />
      </IconAction>
      <Drawer
        anchor="right"
        open={open}
        onClose={onClose}
        title="Conversas"
        description="Retome, busque, renomeie, arquive ou exclua as conversas deste projeto."
        closeLabel="Fechar as conversas"
      >
        {children}
      </Drawer>
    </>
  );
}
