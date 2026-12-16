import { AppIcon } from '../../atoms/app-icon';
import { useMediaQuery, useResizablePanel } from '@/shared/hooks';
import { cn } from '@/shared/utils';
import { Button, Disclosure } from '@mariliz/ui-kit';
import { useId, useState, type KeyboardEvent, type MouseEvent, type ReactNode } from 'react';

import { Link } from 'react-router';

import { usePageTrail } from '../page-header';
import { Splitter } from '../splitter';
import styles from './Workspace.module.scss';

export interface WorkspaceProps {
  title: ReactNode;
  /** A área escolhida na lista: aparece depois do título, como o último nível de onde a pessoa está. */
  section?: ReactNode;
  /** Contagem ou estado curto ao lado do título. */
  meta?: ReactNode;
  /** Uma frase sob o cabeçalho: o que esta área de trabalho é. */
  description?: ReactNode;
  /** Como a tela funciona; abre sob "Como funciona", no mesmo padrão do Page. */
  details?: ReactNode;
  /** Ações da tela inteira, à direita do cabeçalho. */
  actions?: ReactNode;
  /** A lista de navegação da tela (conexões, arquivos). Sem ela, só a área central. */
  sidebar?: ReactNode;
  /** O nome da lista: rotula a região e o botão que a esconde. */
  sidebarLabel?: string;
  /** Guarda a largura e o recolhimento da lista para a próxima abertura. */
  panelKey: string;
  children: ReactNode;
}

const SIDEBAR_WIDTH = { min: 208, initial: 272, step: 24 } as const;
// A mesma janela estreita do menu do aplicativo: abaixo dela a lista não cabe ao lado e passa a ficar por cima.
const NARROW_WINDOW = '(max-width: 863.98px)';

/**
 * Área de trabalho de uma ferramenta: cabeçalho compacto, uma lista redimensionável ao lado e a região central, que cada
 * tela divide como precisar. Ocupa a altura toda; só a lista e as regiões internas rolam, nunca a janela.
 */
export function Workspace({
  title,
  section,
  meta,
  description,
  details,
  actions,
  sidebar,
  sidebarLabel = 'Lista',
  panelKey,
  children
}: WorkspaceProps) {
  // Um nível com o mesmo nome do título só repetiria o que está logo abaixo (a aba "Estado e revisões" de "Regras e assistentes").
  const parents = usePageTrail()
    .slice(0, -1)
    .filter((crumb) => crumb.label !== title);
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

  return (
    <div className={styles.workspace}>
      <header className={styles.bar}>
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
        <div className={styles.heading}>
          {parents.length > 0 ? (
            // A tela é o último nível da trilha e já está no título: aqui ficam só os níveis acima, como links.
            <nav aria-label="Trilha de navegação" className={styles.trail}>
              <ol>
                {parents.map((crumb) => (
                  <li key={crumb.label}>{crumb.to ? <Link to={crumb.to}>{crumb.label}</Link> : crumb.label}</li>
                ))}
              </ol>
            </nav>
          ) : null}
          <h1 className={styles.title}>{title}</h1>
          {section ? <p className={styles.section}>{section}</p> : null}
          {meta ? <p className={styles.meta}>{meta}</p> : null}
        </div>
        {actions ? <div className={styles.actions}>{actions}</div> : null}
      </header>
      {description || details ? (
        <div className={styles.intro}>
          {description ? <p className={styles.description}>{description}</p> : null}
          {details ? <Disclosure summary="Como funciona">{details}</Disclosure> : null}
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
