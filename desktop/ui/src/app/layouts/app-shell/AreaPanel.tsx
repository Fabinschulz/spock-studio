import { useProjectSelectionContext } from '@/features/project-selection';
import { Disclosure } from '@/shared/components';
import { areaLabel, itemLabel, useLocale } from '@/shared/i18n';
import { pathTo } from '@/shared/routing';
import { cn } from '@/shared/utils';
import { ArrowLeftIcon, Button } from '@mariliz/ui-kit';
import { useId, type KeyboardEvent } from 'react';
import { Link, useLocation } from 'react-router';
import styles from './AppShell.module.scss';
import { NavEntry } from './NavEntry';
import { itemHolds, type NavArea, type NavItem } from './navigation';

export const AREA_PANEL_ID = 'painel-da-area';

interface AreaPanelProps {
  area: NavArea;
  /** O aviso de cada item que tem um, pelo id: o Execuções e o Para revisar. */
  badges?: Readonly<Record<string, NavItem['activity']>>;
  /** Janela estreita: o painel abre por cima do conteúdo e Esc o fecha. */
  overlay: boolean;
  /** Dentro da sidebar expandida o título repete o link da área: fica só para o nome acessível. */
  nested?: boolean;
  onDismiss: () => void;
}

/** As telas da área aberta. O nome do painel é o da área, para o leitor de tela dizer onde a pessoa está. */
export function AreaPanel({ area, badges, overlay, nested = false, onDismiss }: AreaPanelProps) {
  const labelId = useId();
  const { t } = useLocale();
  const { selected, restoring, setSwitcherOpen } = useProjectSelectionContext();
  const { pathname } = useLocation();
  const items = area.items.map((item) => {
    const activity = badges?.[item.id];
    const labeled = { ...item, label: itemLabel(item.id, item.label, t) };
    return activity ? { ...labeled, activity } : labeled;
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
      data-nav-accent={area.id}
      className={cn(styles.panel, nested && styles.panelNested, overlay && styles.panelOverlay)}
      onKeyDown={onKeyDown}
    >
      <div className={styles.panelHeader}>
        <p id={labelId} className={cn(styles.panelTitle, nested && styles.panelTitleHidden)}>
          {areaLabel(area.id, area.label, t)}
        </p>
        {/* O que é do projeto diz de qual: assim se distingue do que vale para o computador todo. */}
        {area.projectScoped && selected ? (
          <p className={styles.panelScope} title={selected.displayName}>
            {selected.displayName}
          </p>
        ) : null}
      </div>
      {/* Enquanto o último projeto é reaberto, o aviso espera: senão aparece e some para quem já tem projeto. */}
      {area.needsProjectNotice && !selected && !restoring ? (
        <div className={styles.panelNotice}>
          <p>{area.needsProjectNotice}</p>
          <Button variant="outlined" color="inherit" size="small" onClick={() => setSwitcherOpen(true)}>
            Abrir um projeto
          </Button>
        </div>
      ) : null}
      {groupsOf(ready).map(({ title, items: group }) => (
        <section key={title ?? 'sem-grupo'} className={styles.panelGroup}>
          {title ? <p className={styles.panelGroupTitle}>{title}</p> : null}
          <NavList items={group} label={title} />
        </section>
      ))}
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
      {/* Configurações é um lugar à parte: dali se volta ao trabalho com um clique. */}
      {area.id === 'settings' ? (
        <Link to={pathTo('home')} className={styles.panelBack}>
          <ArrowLeftIcon fontSize="small" aria-hidden="true" />
          <span>Voltar ao Spock</span>
        </Link>
      ) : null}
    </nav>
  );
}

/** Itens seguidos do mesmo grupo formam uma seção; sem grupo, a lista é uma só e sem título. */
function groupsOf(items: readonly NavItem[]): { title?: string; items: NavItem[] }[] {
  const groups: { title?: string; items: NavItem[] }[] = [];
  for (const item of items) {
    const last = groups[groups.length - 1];
    if (last && last.title === item.group) last.items.push(item);
    else groups.push({ title: item.group, items: [item] });
  }
  return groups;
}

function NavList({ items, label }: { items: readonly NavItem[]; label?: string }) {
  return (
    <ul className={styles.nav} role="list" aria-label={label}>
      {items.map((item) => (
        <li key={item.id}>
          <NavEntry item={item} />
        </li>
      ))}
    </ul>
  );
}
