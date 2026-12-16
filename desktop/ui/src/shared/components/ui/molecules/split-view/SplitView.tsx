import { AppIcon } from '../../atoms/app-icon';
import { useNarrowContainer } from '@/shared/hooks';
import { cn } from '@/shared/utils';
import { Drawer } from '@mariliz/ui-kit';
import type { CSSProperties, KeyboardEvent, ReactNode } from 'react';

import { IconAction } from '../../atoms/icon-action';
import styles from './SplitView.module.scss';

export interface SplitNavigation {
  /** Onde o item está na lista filtrada ("3 de 12"). */
  position: string;
  onPrevious?: () => void;
  onNext?: () => void;
}

export interface SplitViewProps {
  /** A lista: continua montada com o painel aberto, então a rolagem e os filtros não se perdem. */
  children: ReactNode;
  /** O detalhe do item escolhido; nulo fecha o painel. */
  detail: ReactNode | null;
  /** Título do painel e nome da região. */
  title: string;
  onClose: () => void;
  navigation?: SplitNavigation;
  /** Largura do conteúdo (em rem) a partir da qual lista e painel ficam lado a lado; abaixo dela o painel vira gaveta. */
  splitAt?: number;
  /** Distância do topo em que o painel para ao rolar: a altura da barra fixa acima dele. */
  stickyTop?: string;
}

/**
 * Lista e detalhe. Com largura, lado a lado, e o painel acompanha a rolagem; sem ela, o detalhe abre numa gaveta, que ocupa a
 * largura toda nas janelas estreitas. O que decide é a largura do conteúdo, não a da janela.
 */
export function SplitView({
  children,
  detail,
  title,
  onClose,
  navigation,
  splitAt = 60,
  stickyTop = '0px'
}: SplitViewProps) {
  const [ref, narrow] = useNarrowContainer(splitAt);
  const open = detail !== null;
  const nav = navigation ? <PanelNavigation {...navigation} /> : null;
  const dismiss = (event: KeyboardEvent) => {
    if (event.key === 'Escape') {
      event.preventDefault();
      onClose();
    }
  };

  return (
    <div
      ref={ref}
      className={cn(styles.split, open && !narrow && styles.open)}
      style={{ '--split-sticky-top': stickyTop } as CSSProperties}
    >
      <div className={styles.main}>{children}</div>
      {open && !narrow ? (
        // eslint-disable-next-line jsx-a11y/no-noninteractive-element-interactions -- o Esc fecha o painel de dentro dele.
        <aside className={styles.panel} aria-label={title} onKeyDown={dismiss}>
          <header className={styles.header}>
            <h2 className={styles.title}>{title}</h2>
            <div className={styles.headerActions}>
              {nav}
              <IconAction label="Fechar o detalhe" shortcut="Esc" onClick={onClose}>
                <AppIcon name="close" size="lg" />
              </IconAction>
            </div>
          </header>
          <div className={styles.body}>{detail}</div>
        </aside>
      ) : null}
      {narrow ? (
        <Drawer anchor="right" open={open} onClose={onClose} title={title} closeLabel="Fechar o detalhe" toggleDrawer>
          {nav ? <div className={styles.drawerNav}>{nav}</div> : null}
          {detail}
        </Drawer>
      ) : null}
    </div>
  );
}

function PanelNavigation({ position, onPrevious, onNext }: SplitNavigation) {
  return (
    <nav className={styles.nav} aria-label="Navegar entre os itens">
      <IconAction label="Item anterior" disabled={!onPrevious} onClick={onPrevious}>
        <AppIcon name="collapse" size="lg" />
      </IconAction>
      <span className={styles.position}>{position}</span>
      <IconAction label="Próximo item" disabled={!onNext} onClick={onNext}>
        <AppIcon name="expand" size="lg" />
      </IconAction>
    </nav>
  );
}
