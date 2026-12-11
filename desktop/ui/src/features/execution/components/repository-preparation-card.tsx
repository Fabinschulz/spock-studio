import { StatusChip, SurfaceCard } from '@/shared/components/ui';
import type { PreparationDecision } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useId } from 'react';

import { viewOfOutcome, viewOfResolution, type PreparationView } from '../domain/repository-preparation';
import type { CatalogState, RepositoryPreparationState } from '../hooks/use-repository-preparation';
import styles from './repository-preparation-card.module.scss';
import { RepositoryPicker } from './repository-picker';

interface RepositoryPreparationCardProps {
  state: RepositoryPreparationState;
  catalog: CatalogState;
  /** A branch em que o agente vai trabalhar; aparece mesmo antes de o ambiente existir. */
  workBranch: string;
  onPrepare: () => void;
  onDecide: (decision: PreparationDecision, value: string) => void;
  onChooseRepository: (url: string) => void;
  onSearchGitHub: (query: string) => void;
}

const STEP_MARK: Record<'done' | 'skipped' | 'warning' | 'failed', string> = {
  done: 'Feito',
  skipped: 'Pulado',
  warning: 'Atenção',
  failed: 'Falhou'
};

function viewOf(state: RepositoryPreparationState, workBranch: string): PreparationView | null {
  if (state.status === 'resolved') return viewOfResolution(state.resolution, workBranch);
  if (state.status === 'done') return viewOfOutcome(state.outcome, workBranch);
  return null;
}

/**
 * "Preparação do projeto": qual projeto e repositório a tarefa usa, onde o agente vai trabalhar e a partir de qual base. Mostra
 * o que o Spock sabe antes de criar qualquer coisa, e o que ele fez depois. Quando falta uma decisão, pergunta; quando algo
 * impede, diz o motivo e o que fazer. A pasta original do projeto nunca é alterada por esta preparação.
 */
export function RepositoryPreparationCard({
  state,
  catalog,
  workBranch,
  onPrepare,
  onDecide,
  onChooseRepository,
  onSearchGitHub
}: RepositoryPreparationCardProps) {
  const titleId = useId();
  const view = viewOf(state, workBranch);
  const busy = state.status === 'resolving' || state.status === 'preparing';
  const ready = state.status === 'done' && state.outcome.state === 'ready';

  return (
    <SurfaceCard as="section" className={styles.root} aria-labelledby={titleId} data-testid="repository-preparation">
      <div className={styles.header}>
        <h2 id={titleId} className={styles.title}>
          Preparação do projeto
        </h2>
        {view ? <StatusChip tone={view.tone}>{view.status}</StatusChip> : null}
      </div>

      {state.status === 'resolving' ? <p className={styles.hint}>Lendo o projeto…</p> : null}
      {state.status === 'preparing' ? (
        <p role="status" className={styles.hint}>
          Preparando o ambiente. Em um repositório novo, baixar pode levar alguns minutos.
        </p>
      ) : null}
      {state.status === 'failed' ? (
        <p role="alert" className={styles.warning}>
          {state.message}
        </p>
      ) : null}

      {view ? (
        <>
          <dl className={styles.facts}>
            {view.rows.map((row) => (
              <div key={row.label}>
                <dt>{row.label}</dt>
                <dd>{row.value}</dd>
              </div>
            ))}
          </dl>

          {view.message ? (
            <p
              role={view.tone === 'danger' ? 'alert' : 'status'}
              className={view.tone === 'danger' ? styles.warning : styles.hint}
            >
              {view.message}
            </p>
          ) : null}
          {view.warnings.length > 0 ? (
            <ul className={styles.warnings} aria-label="Avisos">
              {view.warnings.map((warning) => (
                <li key={warning}>{warning}</li>
              ))}
            </ul>
          ) : null}

          {view.decision ? (
            <div role="group" aria-label={view.decision.question} className={styles.decision}>
              <p className={styles.question}>{view.decision.question}</p>
              <div className={styles.row}>
                {view.decision.options.map((option) => (
                  <Button
                    key={option.value}
                    type="button"
                    size="small"
                    variant="outlined"
                    onClick={() => onDecide(view.decision!, option.value)}
                  >
                    {option.label}
                  </Button>
                ))}
              </div>
            </div>
          ) : null}

          {view.needsRepository ? (
            <RepositoryPicker catalog={catalog} onChoose={onChooseRepository} onSearch={onSearchGitHub} />
          ) : null}

          {view.steps.length > 0 ? (
            <details className={styles.steps}>
              <summary>Ver o que o Spock fez</summary>
              <ol>
                {view.steps.map((step) => (
                  <li key={step.id}>
                    <strong>{STEP_MARK[step.status]}:</strong> {step.label}
                    {step.detail ? ` — ${step.detail}` : ''}
                  </li>
                ))}
              </ol>
            </details>
          ) : null}

          {view.canPrepare && !view.decision ? (
            <div className={styles.row}>
              <Button type="button" size="small" variant="contained" disabled={busy} onClick={onPrepare}>
                {state.status === 'done' ? 'Tentar de novo' : 'Preparar o ambiente'}
              </Button>
              <p className={styles.hint}>
                Cria uma pasta separada, numa branch só desta tarefa. Sua pasta do projeto não é alterada.
              </p>
            </div>
          ) : null}
          {ready ? (
            <p className={styles.hint}>
              O agente trabalha só na pasta do ambiente. Abra o agente nela, não na pasta principal do projeto.
            </p>
          ) : null}
        </>
      ) : null}
    </SurfaceCard>
  );
}
