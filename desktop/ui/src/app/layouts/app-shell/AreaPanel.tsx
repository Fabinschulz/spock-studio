import { useProjectSelectionContext } from '@/features/project-selection';
import { Disclosure } from '@/shared/components';
import { cn } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useId, type KeyboardEvent } from 'react';
import { useLocation } from 'react-router';
import styles from './AppShell.module.scss';
import { NavEntry } from './NavEntry';
import { itemHolds, type NavArea, type NavItem } from './navigation';

export const AREA_PANEL_ID = 'painel-da-area';

/** Em Mais, perguntar e custo não competem com Portfólio/Andamento no primeiro nível do painel. */
const MORE_ASK_IDS = new Set(['assistant', 'usage']);

interface AreaPanelProps {
  area: NavArea;
  /** O aviso de cada item que tem um, pelo id: o Execuções e o Para revisar. */
  badges?: Readonly<Record<string, NavItem['activity']>>;
  /** Janela estreita: o painel abre por cima do conteúdo e Esc o fecha. */
  overlay: boolean;
  onDismiss: () => void;
}

/** As telas da área aberta. O nome do painel é o da área, para o leitor de tela dizer onde a pessoa está. */
export function AreaPanel({ area, badges, overlay, onDismiss }: AreaPanelProps) {
  const labelId = useId();
  const { selected, restoring, setSwitcherOpen } = useProjectSelectionContext();
  const { pathname } = useLocation();
  const items = area.items.map((item) => {
    const activity = badges?.[item.id];
    return activity ? { ...item, activity } : item;
  });
  // Sem projeto, só o que funciona fica à vista; o resto espera numa seção recolhida, aberta se a tela atual é uma delas.
  const waiting = selected ? [] : items.filter((item) => item.needsProject);
  const ready = items.filter((item) => !waiting.includes(item));

  const onKeyDown = (event: KeyboardEvent) => {
    if (overlay && event.key === 'Escape') onDismiss();
  };

  return (
    // O Esc aqui só fecha a gaveta da janela estreita; quem navega são os links, que já são interativos.
    // eslint-disable-next-line jsx-a11y/no-noninteractive-element-interactions
    <nav
      id={AREA_PANEL_ID}
      aria-labelledby={labelId}
      className={cn(styles.panel, overlay && styles.panelOverlay)}
      onKeyDown={onKeyDown}
    >
      <p id={labelId} className={styles.panelTitle}>
        {area.label}
      </p>
      {/* Enquanto o último projeto é reaberto, o aviso espera: senão aparece e some para quem já tem projeto. */}
      {area.needsProjectNotice && !selected && !restoring ? (
        <div className={styles.panelNotice}>
          <p>{area.needsProjectNotice}</p>
          <Button variant="outlined" color="inherit" size="small" onClick={() => setSwitcherOpen(true)}>
            Abrir um projeto
          </Button>
        </div>
      ) : null}
      {area.id === 'more' ? <MoreLists items={ready} pathname={pathname} /> : <NavList items={ready} />}
      {waiting.length > 0 ? (
        <Disclosure
          key={waiting.some((item) => itemHolds(item, pathname)) ? 'aberta' : 'recolhida'}
          className={styles.panelLater}
          summary="Depois de abrir um projeto"
          defaultOpen={waiting.some((item) => itemHolds(item, pathname))}
        >
          <NavList items={waiting} />
        </Disclosure>
      ) : null}
    </nav>
  );
}

function MoreLists({ items, pathname }: { items: readonly NavItem[]; pathname: string }) {
  const ask = items.filter((item) => MORE_ASK_IDS.has(item.id));
  const main = items.filter((item) => !MORE_ASK_IDS.has(item.id));
  const askOpen = ask.some((item) => itemHolds(item, pathname));

  return (
    <>
      <NavList items={main} />
      {ask.length > 0 ? (
        <Disclosure
          key={askOpen ? 'ask-aberta' : 'ask-recolhida'}
          className={styles.panelLater}
          summary="Perguntar e acompanhar custo"
          defaultOpen={askOpen}
        >
          <NavList items={ask} />
        </Disclosure>
      ) : null}
    </>
  );
}

function NavList({ items }: { items: readonly NavItem[] }) {
  return (
    <ul className={styles.nav} role="list">
      {items.map((item) => (
        <li key={item.id}>
          <NavEntry item={item} />
        </li>
      ))}
    </ul>
  );
}
