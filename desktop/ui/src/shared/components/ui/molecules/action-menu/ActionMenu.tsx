import { AppIcon, type AppIconName } from '../../atoms/app-icon';
import { IconAction } from '../../atoms/icon-action';
import { MenuItem } from '@mariliz/ui-kit';
import { Menu } from '@mui/material';
import { useId, useState, type ReactNode } from 'react';

import styles from './ActionMenu.module.scss';

export interface ActionMenuItem {
  id: string;
  label: string;
  icon?: AppIconName;
  /** Marca o item como escolha de um grupo (menuitemradio): o leitor de tela anuncia o estado. */
  checked?: boolean;
  tone?: 'danger';
  disabled?: boolean;
  onSelect: () => void;
}

export interface ActionMenuProps {
  /** Nome do botão e do menu. */
  label: string;
  /** Ícone do botão que abre o menu. */
  icon?: AppIconName;
  items: readonly ActionMenuItem[];
  disabled?: boolean;
  /** Conteúdo do botão no lugar do ícone (ex.: um rótulo curto). */
  trigger?: ReactNode;
  className?: string;
}

/** Menu de ações de um botão só de ícone: MUI cuida de foco, setas e Esc; o kit dá a aparência dos itens. */
export function ActionMenu({ label, icon = 'more', items, disabled, trigger, className }: ActionMenuProps) {
  const menuId = useId();
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const close = () => setAnchor(null);
  const radio = items.some((item) => item.checked !== undefined);

  return (
    <>
      <IconAction
        label={label}
        className={className}
        disabled={disabled}
        aria-haspopup="menu"
        aria-expanded={anchor ? true : undefined}
        aria-controls={anchor ? menuId : undefined}
        onClick={(event) => setAnchor(event.currentTarget)}
      >
        {trigger ?? <AppIcon name={icon} />}
      </IconAction>
      <Menu
        id={menuId}
        anchorEl={anchor}
        open={anchor !== null}
        onClose={close}
        slotProps={{ list: { 'aria-label': label, dense: true } }}
      >
        {items.map((item) => (
          <MenuItem
            key={item.id}
            role={radio ? 'menuitemradio' : 'menuitem'}
            aria-checked={radio ? Boolean(item.checked) : undefined}
            selected={Boolean(item.checked)}
            disabled={item.disabled}
            className={item.tone === 'danger' ? styles.danger : undefined}
            onClick={() => {
              close();
              item.onSelect();
            }}
          >
            <span className={styles.item}>
              {item.icon ? <AppIcon name={item.icon} size="sm" /> : null}
              {item.label}
              {item.checked ? <AppIcon name="check" size="sm" className={styles.check} /> : null}
            </span>
          </MenuItem>
        ))}
      </Menu>
    </>
  );
}
