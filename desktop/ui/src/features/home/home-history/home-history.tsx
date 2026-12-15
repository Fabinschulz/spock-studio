import { IconAction } from '@/shared/components';
import { Drawer, TimeOClockIcon } from '@mariliz/ui-kit';
import type { ReactNode } from 'react';

interface HomeHistoryProps {
  open: boolean;
  onOpen: () => void;
  onClose: () => void;
  /** Pedidos anteriores, atividades e projetos recentes: só são montados enquanto o painel está aberto. */
  children: ReactNode;
}

/** O histórico e a atividade saem da página e ficam a um clique, ao lado da conversa, sem tirá-la da tela. */
export function HomeHistory({ open, onOpen, onClose, children }: HomeHistoryProps) {
  return (
    <>
      <IconAction label="Histórico e atividades" size="medium" aria-haspopup="dialog" onClick={onOpen}>
        <TimeOClockIcon fontSize="small" />
      </IconAction>
      <Drawer
        anchor="right"
        open={open}
        onClose={onClose}
        title="Histórico e atividades"
        description="Pedidos anteriores e o que está em andamento neste projeto."
        closeLabel="Fechar o histórico"
      >
        {children}
      </Drawer>
    </>
  );
}
