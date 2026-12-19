import { AppIcon } from '../../atoms/app-icon';
import { useMediaQuery, useResizablePanel } from '@/shared/hooks';
import { cn } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useId, useState, type KeyboardEvent, type MouseEvent, type ReactNode } from 'react';

import { PageHeader, usePageTrail, type Crumb } from '../page-header';
import { PageTabs, usePageTabs } from '../page-tabs';
import { Splitter } from '../splitter';
import styles from './Workspace.module.scss';

export interface WorkspaceProps {
  title: string;
  /** A área escolhida na lista: entra na trilha depois do título, como o último nível de onde a pessoa está. */
  section?: string;
  /** Contagem ou estado curto ao lado do título. */
  meta?: ReactNode;
  /** Uma frase sob o cabeçalho: o que esta área de trabalho é. */
  description?: ReactNode;
  /** Como a tela funciona; abre sob "Como funciona", no mesmo padrão do Page. */
  details?: ReactNode;
  /** Ações da tela inteira, à direita do cabeçalho. */
  actions?: ReactNode;
  /** O estado da tela numa linha, sob o título (um `WorkspaceStatusLine`). */
  status?: ReactNode;
  /** A lista de navegação da tela (conexões, arquivos). Sem ela, só a área central. */
  sidebar?: ReactNode;
  /** O nome da lista: rotula a região e o botão que a esconde. */
  sidebarLabel?: string;
  /** Guarda a largura e o recolhimento da lista para a próxima abertura. */
  panelKey: string;
  children: ReactNode;
}

/** As telas do projeto (Regras, Conhecimento, Arquitetura, Banco) guardam a mesma largura da lista: trocar de uma para outra não a move. */
export const PROJECT_WORKSPACE_PANEL = 'project';

const SIDEBAR_WIDTH = { min: 208, initial: 272, step: 24 } as const;
// A mesma janela estreita do menu do aplicativo: abaixo dela a lista não cabe ao lado e passa a ficar por cima.
const NARROW_WINDOW = '(max-width: 863.98px)';

/**
 * Área de trabalho de uma ferramenta: o mesmo cabeçalho do `Page` (trilha, título, descrição, ações), uma lista
 * redimensionável ao lado e a região central, que cada tela divide como precisar. Ocupa a altura toda; só a lista e as
 * regiões internas rolam, nunca a janela.
 */
export function Workspace({
  title,
  section,
  meta,
  description,
  details,
  actions,
  status,
  sidebar,
  sidebarLabel = 'Lista',
  panelKey,
  children
}: WorkspaceProps) {
  // A trilha leva só os níveis acima da tela: a tela é o título e a área escolhida na lista vem logo depois dele. O último
  // nível que o shell manda (a aba "Estado e revisões" de "Regras e assistentes") sai: quem diz a área aqui é a lista.
  const pageTrail = usePageTrail();
  const tabs = usePageTabs();
  const parents = pageTrail.slice(0, -1).filter((crumb) => crumb.label !== title);
  const trail: Crumb[] = parents;
  const heading = [section, meta].filter(Boolean).join(' · ');
  const panel = useResizablePanel({ key: panelKey, min: SIDEBAR_WIDTH.min, initial: SIDEBAR_WIDTH.initial });
  const narrow = useMediaQuery(NARROW_WINDOW);
  const [peeking, setPeeking] = useState(false);
  const sidebarId = useId();

  const hasSidebar = sidebar !== undefined && sidebar !== null;
  const visible = hasSidebar && (narrow ? peeking : !panel.collapsed);
  const toggle = () => (narrow ? setPeeking((value) => !value) : panel.toggle());
  // O Esc só fecha a lista quando ela está por cima do conteúdo.
  const dismiss = (event: KeyboardEvent) => {
    if (event.key === 'Escape' && narrow && peeking) setPeeking(false);
  };
  // Escolher algo na lista por cima do conteúdo a fecha: ela já cumpriu o papel e voltaria a tapar o que se escolheu.
  const choose = (event: MouseEvent) => {
    if (narrow && peeking && event.target instanceof Element && event.target.closest('button, a')) setPeeking(false);
  };
  const name = sidebarLabel.toLowerCase();
  // As abas do item do menu (as telas que ele reúne) ficam sob o cabeçalho, como nas telas de página: a linha do
  // cabeçalho cede a borda inferior para a das abas não dobrar a linha.
  const showTabs = tabs !== null && tabs.tabs.length > 1;

  return (
    <div className={styles.workspace}>
      <div className={cn(styles.head, hasSidebar && styles.withToggle, showTabs && styles.withTabs)}>
        {hasSidebar ? (
          <Button
            variant="text"
            color="inherit"
            size="small"
            className={styles.toggle}
            aria-label={visible ? `Esconder ${name}` : `Mostrar ${name}`}
            aria-expanded={visible}
            aria-controls={visible ? sidebarId : undefined}
            onClick={toggle}
          >
            <AppIcon name="navigationPanel" size="lg" />
          </Button>
        ) : null}
        <div className={styles.header}>
          <PageHeader
            title={title}
            meta={heading || undefined}
            description={description}
            details={details}
            breadcrumb={trail}
            actions={actions}
            compact
          />
          {status}
        </div>
      </div>
      {showTabs ? (
        <div className={styles.tabs}>
          <PageTabs set={tabs} />
        </div>
      ) : null}

      <div className={styles.body}>
        {visible ? (
          // eslint-disable-next-line jsx-a11y/no-noninteractive-element-interactions -- o Esc fecha a lista sobreposta.
          <aside
            id={sidebarId}
            aria-label={sidebarLabel}
            className={cn(styles.sidebar, narrow && styles.overlay)}
            style={{ width: panel.size }}
            onKeyDown={dismiss}
            onClick={choose}
          >
            <div className={styles.sidebarBody}>{sidebar}</div>
            {narrow ? null : (
              <Splitter
                orientation="vertical"
                growsToward="end"
                label={`Largura de ${name}`}
                size={panel.size}
                min={SIDEBAR_WIDTH.min}
                max={panel.max}
                step={SIDEBAR_WIDTH.step}
                onResize={panel.resize}
              />
            )}
          </aside>
        ) : null}
        <div className={styles.main}>{children}</div>
      </div>
    </div>
  );
}
