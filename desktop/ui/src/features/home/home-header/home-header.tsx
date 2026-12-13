import { pathTo, paths } from '@/shared/routing';
import { FolderIcon } from '@mariliz/ui-kit';
import type { ReactNode } from 'react';
import { Link } from 'react-router';

import { greetingFor } from './greeting';
import styles from './home-header.module.scss';

export interface HomeWorkspaceFacts {
  /** `null` enquanto o motor não confirmou. */
  harness: boolean | null;
  model: boolean | null;
  agent: boolean | null;
  connections: boolean | null;
  /** Ausente quando a tela não leu execuções. `null` enquanto a leitura não voltou. */
  awaitingApproval?: number | null;
  running?: number | null;
}

interface HomeHeaderProps {
  /** O projeto aberto; sem ele o cabeçalho diz que nenhum está aberto e convida a escolher. */
  projectName?: string | null;
  /** O caminho abreviado pelo host, nunca o completo. Identifica a pasta quando há dois projetos com o mesmo nome. */
  projectPath?: string | null;
  meta?: string | null;
  /** Indicadores de Workspace (Harness, modelo, conexões): só leitura, sem segundo apply. */
  facts?: HomeWorkspaceFacts | null;
  /** Ações do cabeçalho (abrir ou trocar de projeto), à direita da identificação do projeto. */
  actions?: ReactNode;
  /** O relógio, para o teste fixar a hora da saudação. */
  now?: Date;
}

function tone(ok: boolean | null): 'ok' | 'warn' | 'muted' {
  if (ok === null) return 'muted';
  return ok ? 'ok' : 'warn';
}

function Indicator({ to, label, value, ready }: { to: string; label: string; value: string; ready: boolean | null }) {
  return (
    <li>
      <Link className={styles.indicator} data-tone={tone(ready)} to={to} aria-label={`${label}: ${value}`}>
        <span className={styles.indicatorLabel}>{label}</span>
        <span className={styles.indicatorValue}>{value}</span>
      </Link>
    </li>
  );
}

function harnessLabel(applied: boolean | null): string {
  if (applied === null) return 'Conferindo';
  return applied ? 'Aplicado' : 'Não configurado';
}

function modelLabel(model: boolean | null, agent: boolean | null): string {
  if (model) return 'Provedor';
  if (agent) return 'Agente';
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

/** Quem a pessoa é para o Spock agora: a hora, o projeto aberto e o que dá para fazer, numa faixa baixa antes do pedido. */
export function HomeHeader({
  projectName = null,
  projectPath = null,
  meta = null,
  facts = null,
  actions,
  now
}: HomeHeaderProps) {
  const modelReady = facts ? Boolean(facts.model || facts.agent) : null;
  const modelKnown = facts ? facts.model !== null || facts.agent !== null : null;

  return (
    <header className={styles.header}>
      <div className={styles.bar}>
        <p className={styles.workspace}>
          <FolderIcon fontSize="small" aria-hidden="true" />
          {projectName ? (
            <>
              <span className="visually-hidden">Projeto aberto: </span>
              <span className={styles.name}>{projectName}</span>
              {projectPath ? (
                <span className={styles.path} title={projectPath}>
                  {projectPath}
                </span>
              ) : null}
            </>
          ) : (
            <span className={styles.none}>Nenhum projeto aberto</span>
          )}
        </p>
        {actions ? <div className={styles.actions}>{actions}</div> : null}
      </div>
      {facts ? (
        <ul className={styles.indicators} aria-label="Estado da inteligência">
          {projectName ? (
            <Indicator to={paths.configure} label="Harness" value={harnessLabel(facts.harness)} ready={facts.harness} />
          ) : null}
          <Indicator
            to={paths.connectionsModels}
            label="Modelo"
            value={modelLabel(facts.model, facts.agent)}
            ready={modelKnown ? modelReady : null}
          />
          {projectName ? (
            <Indicator
              to={paths.integrations}
              label="Conexões"
              value={connectionsLabel(facts.connections)}
              ready={facts.connections}
            />
          ) : null}
          {projectName && facts.awaitingApproval !== undefined ? (
            <Indicator
              to={pathTo('review')}
              label="Aprovações"
              value={countLabel(facts.awaitingApproval, 'Nenhuma')}
              ready={facts.awaitingApproval === null ? null : facts.awaitingApproval === 0}
            />
          ) : null}
          {projectName && facts.running !== undefined ? (
            <Indicator
              to={pathTo('runs')}
              label="Em andamento"
              value={countLabel(facts.running, 'Nenhuma')}
              ready={facts.running === null ? null : true}
            />
          ) : null}
        </ul>
      ) : null}
      <div className={styles.heading}>
        <p className={styles.greeting}>{greetingFor(now ?? new Date())}</p>
        <h1 className={styles.title}>O que você quer realizar?</h1>
        <p className={styles.lead}>
          Nada muda no seu projeto sem a sua aprovação.
          {projectName ? null : ' Abra um projeto para continuar.'}
        </p>
        {meta ? <p className={styles.meta}>{meta}</p> : null}
      </div>
    </header>
  );
}
