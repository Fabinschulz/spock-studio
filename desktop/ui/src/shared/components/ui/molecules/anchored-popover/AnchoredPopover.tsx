import { Popover } from '@mui/material';
import type { ReactNode } from 'react';

export interface AnchoredPopoverProps {
  /** Mesmo id que o botão de origem aponta em `aria-controls`. */
  id: string;
  /** O botão de origem; `null` mantém o painel fechado. */
  anchor: HTMLElement | null;
  /** Nome do painel para o leitor de tela. */
  label: string;
  onClose: () => void;
  className?: string;
  children: ReactNode;
}

/**
 * Painel pequeno preso a um botão, com foco contido, Esc e retorno do foco ao botão. O kit só tem Drawer e Modal, que
 * ocupam a tela inteira: por isso este é o único ponto do app que usa o Popover do MUI.
 */
export function AnchoredPopover({ id, anchor, label, onClose, className, children }: AnchoredPopoverProps) {
  return (
    <Popover
      id={id}
      open={anchor !== null}
      anchorEl={anchor}
      onClose={onClose}
      anchorOrigin={{ vertical: 'bottom', horizontal: 'left' }}
      transformOrigin={{ vertical: 'top', horizontal: 'left' }}
      slotProps={{ paper: { className, role: 'dialog', 'aria-label': label } }}
    >
      {children}
    </Popover>
  );
}
