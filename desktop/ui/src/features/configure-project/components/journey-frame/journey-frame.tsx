import { AppIcon } from '@/shared/components';
import { PageHeader, PageTabs, usePageTabs, usePageTrail, WizardSteps } from '@/shared/components/ui';
import { Button } from '@mariliz/ui-kit';
import { useEffect, useRef } from 'react';
import { journeySteps } from '../../constants/journey-steps';
import { usePanelOpen } from '../../hooks/use-panel-open';
import styles from './journey-frame.module.scss';
import type { JourneyStepId } from '../../types/journey';
import type { JourneyFrameProps } from './types';

const DEFAULT_DETAILS =
  'Nada muda no repositório antes da sua aprovação. Você pode voltar às etapas anteriores e revisar a diferença do plano.';

export function JourneyFrame({
  step,
  issue,
  skipped,
  details = DEFAULT_DETAILS,
  glance,
  panel,
  live = false,
  onSelectStep,
  children
}: JourneyFrameProps) {
  const { open, toggle, close } = usePanelOpen();
  const trail = usePageTrail();
  const tabs = usePageTabs();
  const toggleButton = useRef<HTMLButtonElement>(null);
  const panelElement = useRef<HTMLElement>(null);
  const hasPanel = panel !== undefined;
  const showPanel = hasPanel && open;
  const focusPanelWhenShown = useRef(false);

  // Abrir o painel pelo botão leva o foco para ele: em janelas estreitas ele cobre o conteúdo, e o painel só tem texto,
  // então sem isto o foco ficaria no botão, fora dele, e o Esc não teria a quem se dirigir. O painel começa fechado; só
  // abre quando a pessoa pede.
  useEffect(() => {
    if (!showPanel || !focusPanelWhenShown.current) return;
    focusPanelWhenShown.current = false;
    panelElement.current?.focus({ preventScroll: true });
  }, [showPanel]);

  // Esc, de dentro do painel, o fecha e devolve o foco ao botão que o abriu.
  // O ouvinte é registrado no elemento, e não como `onKeyDown` do <aside>, porque o <aside> não é um controle: o foco
  // chega a ele só por código, e o Esc sobe dos botões e links de dentro, se houver.
  useEffect(() => {
    const element = panelElement.current;
    if (!showPanel || !element) return;
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key !== 'Escape') return;
      close();
      toggleButton.current?.focus();
    };
    element.addEventListener('keydown', onKeyDown);
    return () => element.removeEventListener('keydown', onKeyDown);
  }, [showPanel, close]);

  return (
    <div className={styles.workbench} data-panel={showPanel ? 'open' : 'closed'}>
      <div className={styles.content}>
        <PageHeader
          title="Preparar o projeto para a IA"
          description="Descoberta, ambiente de IA e plano com aprovação."
          details={details}
          breadcrumb={trail}
          actions={
            hasPanel ? (
              <Button
                ref={toggleButton}
                variant="text"
                color="inherit"
                className={styles.toggle}
                aria-expanded={open}
                aria-controls="painel-contexto"
                aria-label={open ? 'Recolher o painel de contexto' : 'Abrir o painel de contexto'}
                onClick={() => {
                  focusPanelWhenShown.current = !open;
                  toggle();
                }}
              >
                <AppIcon name="sidePanel" />
                {live && !open ? <span className={styles.pip} aria-hidden="true" /> : null}
              </Button>
            ) : null
          }
        />
        <PageTabs set={tabs} />
        <WizardSteps
          steps={journeySteps}
          currentId={step}
          skippedIds={skipped}
          issue={issue}
          onSelect={onSelectStep ? (id) => onSelectStep(id as JourneyStepId) : undefined}
        />
        {glance}
        {children}
      </div>

      {showPanel ? (
        <aside
          ref={panelElement}
          id="painel-contexto"
          className={styles.panel}
          aria-label="Contexto da configuração"
          tabIndex={-1}
        >
          <div className={styles.panelBody}>{panel}</div>
        </aside>
      ) : null}
    </div>
  );
}
