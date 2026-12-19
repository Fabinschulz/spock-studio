import type { HomeWorkspaceFacts } from '../home-header/home-header';
import { pathTo, paths } from '@/shared/routing';
import { Button } from '@mariliz/ui-kit';
import { Link } from 'react-router';

import styles from './intelligence-posture-strip.module.scss';

interface SetupProgress {
  /** Quantos primeiros passos o motor já confirmou. */
  done: number;
  /** Total de primeiros passos do guia. */
  total: number;
  /** Rota do próximo passo; ausente quando o próximo é só abrir projeto. */
  to?: string;
  /** Dispara a escolha de pasta quando o próximo passo é o projeto. */
  onPickProject?: () => void;
}

interface IntelligencePostureStripProps {
  facts: HomeWorkspaceFacts;
  /** Com projeto aberto, Harness e integrações entram na faixa. */
  projectOpen: boolean;
  /** Conexões que pedem atenção na Visão geral; só aparece quando há pelo menos uma. */
  connectionsAttention?: number;
  /** Progresso dos primeiros passos: número + atalho para o próximo. */
  setupProgress?: SetupProgress | null;
}

function tone(ok: boolean | null): 'ok' | 'warn' | 'muted' {
  if (ok === null) return 'muted';
  return ok ? 'ok' : 'warn';
}

function Indicator({ to, label, value, ready }: { to: string; label: string; value: string; ready: boolean | null }) {
  return (
    <li>
      <Link className={styles.cell} data-tone={tone(ready)} to={to} aria-label={`${label}: ${value}`}>
        <span className={styles.label}>{label}</span>
        <span className={styles.value}>{value}</span>
      </Link>
    </li>
  );
}

function harnessLabel(applied: boolean | null): string {
  if (applied === null) return 'Conferindo';
  return applied ? 'Pronto' : 'A preparar';
}

function modelLabel(model: boolean | null, agent: boolean | null): string {
  if (model) return 'Configurado';
  if (agent) return 'Pelo seu assistente';
  if (model === null && agent === null) return 'Conferindo';
  return 'Não configurado';
}

function connectionsLabel(connected: boolean | null): string {
  if (connected === null) return 'Conferindo';
  return connected ? 'Vinculadas' : 'Nenhuma';
}

function countLabel(count: number | null, none: string): string {
  if (count === null) return 'Conferindo';
  return count === 0 ? none : String(count);
}

/** Uma faixa só com leitura do workspace e da atividade aberta; os atalhos levam à tela certa. */
export function IntelligencePostureStrip({
  facts,
  projectOpen,
  connectionsAttention = 0,
  setupProgress = null
}: IntelligencePostureStripProps) {
  const modelReady = Boolean(facts.model || facts.agent);
  const modelKnown = facts.model !== null || facts.agent !== null;
  const setupDone = setupProgress ? setupProgress.done >= setupProgress.total : null;
  const setupValue = setupProgress ? `${setupProgress.done}/${setupProgress.total}` : null;

  return (
    <ul className={styles.strip} aria-label="Situação do projeto">
      {setupProgress && setupValue ? (
        setupProgress.to ? (
          <Indicator to={setupProgress.to} label="Primeiros passos" value={setupValue} ready={setupDone} />
        ) : (
          <li>
            <Button
              variant="text"
              color="inherit"
              className={styles.cell}
              data-tone={tone(setupDone)}
              aria-label={`Primeiros passos: ${setupValue}`}
              onClick={setupProgress.onPickProject}
            >
              <span className={styles.label}>Primeiros passos</span>
              <span className={styles.value}>{setupValue}</span>
            </Button>
          </li>
        )
      ) : null}
      {projectOpen ? (
        <Indicator to={paths.configure} label="Ambiente" value={harnessLabel(facts.harness)} ready={facts.harness} />
      ) : null}
      <Indicator
        to={paths.connectionsModels}
        label="Modelo"
        value={modelLabel(facts.model, facts.agent)}
        ready={modelKnown ? modelReady : null}
      />
      {projectOpen ? (
        <Indicator
          to={paths.integrations}
          label="Conexões"
          value={connectionsLabel(facts.connections)}
          ready={facts.connections}
        />
      ) : null}
      {connectionsAttention > 0 ? (
        <Indicator to={pathTo('connections')} label="Atenção" value={String(connectionsAttention)} ready={false} />
      ) : null}
      {projectOpen && facts.awaitingApproval !== undefined ? (
        <Indicator
          to={pathTo('review')}
          label="Para revisar"
          value={countLabel(facts.awaitingApproval, 'Nenhuma')}
          ready={facts.awaitingApproval === null ? null : facts.awaitingApproval === 0}
        />
      ) : null}
      {projectOpen && facts.running !== undefined ? (
        <Indicator
          to={pathTo('runs')}
          label="Em andamento"
          value={countLabel(facts.running, 'Nenhuma')}
          ready={facts.running === null ? null : true}
        />
      ) : null}
    </ul>
  );
}
