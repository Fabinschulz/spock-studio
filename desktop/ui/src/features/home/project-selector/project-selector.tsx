import { readKnowledge } from '@/features/project';
import { errorMessage, type EngineClient } from '@/shared/api';
import { AppIcon } from '@/shared/components';
import { paths } from '@/shared/routing';
import { Button } from '@mariliz/ui-kit';
import { Popover } from '@mui/material';
import { useEffect, useId, useState } from 'react';
import { Link } from 'react-router';

import type { HomeWorkspaceFacts } from '../home-header';
import { homeStatusOf } from '../home-status';
import { IntelligencePostureStrip } from '../intelligence-posture';
import styles from './project-selector.module.scss';

interface ProjectSelectorProps {
  client: EngineClient;
  projectId: string | null;
  projectName: string | null;
  /** O que o motor confirmou do projeto; nulo enquanto o motor não responde. */
  facts: HomeWorkspaceFacts | null;
  connectionsAttention: number;
  /** Sem projeto: escolhe a pasta e segue para a preparação. */
  onOpen: () => void;
  /** Com projeto: troca por outro (a troca de projeto do app ou a escolha de pasta). */
  onSwitch: () => void;
}

type BrainState =
  | { status: 'loading' }
  | { status: 'ready'; indexed: number; outdated: number; pending: number; running: boolean }
  | { status: 'failed'; message: string };

function brainLabel(state: BrainState): string {
  if (state.status === 'loading') return 'Conferindo';
  if (state.status === 'failed') return 'Não deu para ler';
  if (!state.running) return 'Inteligência local parada';
  if (state.indexed === 0) return 'Ainda não indexado';
  const stale = state.outdated + state.pending;
  return stale > 0 ? `${state.indexed} arquivos, ${stale} a atualizar` : `${state.indexed} arquivos no índice`;
}

/** O Brain só é lido com o painel aberto: abrir a Home não dispara leitura do índice. */
function BrainLine({ client, projectId }: { client: EngineClient; projectId: string }) {
  const [state, setState] = useState<BrainState>({ status: 'loading' });
  useEffect(() => {
    let alive = true;
    readKnowledge(client, projectId).then(
      (knowledge) => {
        if (!alive) return;
        setState({
          status: 'ready',
          indexed: knowledge.indexed,
          outdated: knowledge.outdated,
          pending: knowledge.pending,
          running: knowledge.indexState === 'read'
        });
      },
      (cause: unknown) => {
        if (alive) setState({ status: 'failed', message: errorMessage(cause, 'Não foi possível ler o Brain.') });
      }
    );
    return () => {
      alive = false;
    };
  }, [client, projectId]);

  const tone =
    state.status === 'loading'
      ? 'muted'
      : state.status === 'ready' && state.running && state.indexed > 0 && state.outdated + state.pending === 0
        ? 'ok'
        : 'warn';
  return (
    <Link
      className={styles.brain}
      data-tone={tone}
      to={paths.projectKnowledge}
      aria-label={`Brain: ${brainLabel(state)}`}
    >
      <AppIcon name="brain" size="sm" />
      <span className={styles.brainLabel}>Brain</span>
      <span className={styles.brainValue}>{brainLabel(state)}</span>
    </Link>
  );
}

/**
 * De qual projeto é a conversa, e se ele está pronto: um botão compacto que abre o estado do projeto (ambiente, modelo,
 * conexões, Brain) e a troca de projeto. Sem projeto, o botão já é o de abrir um.
 */
export function ProjectSelector({
  client,
  projectId,
  projectName,
  facts,
  connectionsAttention,
  onOpen,
  onSwitch
}: ProjectSelectorProps) {
  const panelId = useId();
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);

  if (!projectId || !projectName) {
    return (
      <Button variant="outlined" size="small" startIcon={<AppIcon name="projectOpen" size="sm" />} onClick={onOpen}>
        Abrir projeto
      </Button>
    );
  }

  const status = facts
    ? homeStatusOf(facts, true, connectionsAttention)
    : { label: 'Conferindo', tone: 'muted' as const };
  return (
    <>
      <button
        type="button"
        className={styles.trigger}
        aria-haspopup="dialog"
        aria-expanded={anchor ? true : undefined}
        aria-controls={anchor ? panelId : undefined}
        onClick={(event) => setAnchor(event.currentTarget)}
      >
        <AppIcon name="project" size="sm" />
        <span className="visually-hidden">Projeto aberto: </span>
        <span className={styles.name}>{projectName}</span>
        <span className={styles.dot} data-tone={status.tone} aria-hidden="true" />
        <span className="visually-hidden">, {status.label}</span>
        <AppIcon name="expand" size="sm" />
      </button>
      <Popover
        id={panelId}
        open={anchor !== null}
        anchorEl={anchor}
        onClose={() => setAnchor(null)}
        anchorOrigin={{ vertical: 'bottom', horizontal: 'left' }}
        transformOrigin={{ vertical: 'top', horizontal: 'left' }}
        slotProps={{ paper: { className: styles.panel, role: 'dialog', 'aria-label': `Projeto ${projectName}` } }}
      >
        <div className={styles.head}>
          <p className={styles.title}>{projectName}</p>
          <p className={styles.status} data-tone={status.tone}>
            {status.label}
          </p>
        </div>
        {facts ? (
          <IntelligencePostureStrip facts={facts} projectOpen connectionsAttention={connectionsAttention} />
        ) : null}
        {facts ? <BrainLine client={client} projectId={projectId} /> : null}
        <div className={styles.actions}>
          <Button
            variant="outlined"
            size="small"
            startIcon={<AppIcon name="projectOpen" size="sm" />}
            onClick={() => {
              setAnchor(null);
              onSwitch();
            }}
          >
            Trocar de projeto
          </Button>
        </div>
      </Popover>
    </>
  );
}
