import { Button, Drawer } from '@mariliz/ui-kit';
import { useState, type ReactNode } from 'react';

interface DetailsDrawerProps {
  /** O texto do botão diz o que há dentro, para a pessoa decidir se vale abrir. */
  trigger: string;
  title: string;
  description?: string;
  children: ReactNode;
}

/** Texto longo de apoio fica atrás de um botão, num painel lateral, em vez de empurrar a tela. */
export function DetailsDrawer({ trigger, title, description, children }: DetailsDrawerProps) {
  const [open, setOpen] = useState(false);

  return (
    <>
      <Button type="button" variant="outlined" size="small" onClick={() => setOpen(true)}>
        {trigger}
      </Button>
      <Drawer
        anchor="right"
        open={open}
        onClose={() => setOpen(false)}
        title={title}
        description={description}
        closeLabel="Fechar o detalhe"
      >
        {children}
      </Drawer>
    </>
  );
}
