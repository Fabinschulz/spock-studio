import type { SelectedProject } from '@/features/project-selection';
import { Disclosure, InlineNotice, PageSection, ResourceView, StatusChip } from '@/shared/components';
import { useAsyncResource } from '@/shared/hooks';
import type { IdeDiagnostic, IdeDiagnostics } from '@/shared/schema';
import { formatEngineDate, plural } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useCallback } from 'react';

import {
  activityLabel,
  capabilitySupportLabel,
  configuredChip,
  contextChip,
  denialLabel,
  divergenceLabel,
  endOfTurnText,
  mostFrequentDenial
} from '../domain/ide-diagnostics';
import type { AgentApi } from '../service/agent-api';
import styles from './ide-diagnostics-section.module.scss';

const TITLE = 'Diagnóstico por IDE';

/** C4: o que cada ferramenta de IA fez com o Spock neste projeto. Só lê; nada aqui muda arquivo. */
export function IdeDiagnosticsSection({ api, project }: { api: AgentApi; project: SelectedProject | null }) {
  if (!project) {
    return (
      <PageSection title={TITLE}>
        <InlineNotice tone="info" title="Abra um projeto para ver o diagnóstico">
          O diagnóstico é de um projeto por vez. Abra a pasta do projeto no Spock e volte a esta tela.
        </InlineNotice>
      </PageSection>
    );
  }
  return <ProjectDiagnostics key={project.projectId} api={api} projectId={project.projectId} />;
}

function ProjectDiagnostics({ api, projectId }: { api: AgentApi; projectId: string }) {
  const diagnostics = useAsyncResource(
    useCallback(() => api.ideDiagnostics(projectId), [api, projectId]),
    { keepPrevious: true }
  );

  return (
    <PageSection
      title={TITLE}
      description="O que cada ferramenta de IA consultou no Spock, a versão do contexto que recebeu e o que fugiu do esperado. Só leitura."
      action={
        <Button type="button" variant="outlined" size="small" onClick={() => diagnostics.reload()}>
          Ler de novo
        </Button>
      }
    >
      <ResourceView
        resource={diagnostics}
        loading="Lendo o diagnóstico…"
        fallbackError="Não foi possível ler o diagnóstico das ferramentas."
      >
        {(value) => <DiagnosticsView value={value} />}
      </ResourceView>
    </PageSection>
  );
}

function DiagnosticsView({ value }: { value: IdeDiagnostics }) {
  const { other } = value;
  return (
    <div className={styles.body}>
      <p className={styles.note}>
        Versão atual do contexto deste projeto: <strong>{value.contextVersion ?? 'ainda não calculada'}</strong>. Lido{' '}
        {formatEngineDate(value.generatedAt)}.
      </p>
      <ul className={styles.list} aria-label="Diagnóstico por ferramenta">
        {value.ides.map((ide) => (
          <li key={ide.id} className={styles.card}>
            <IdeCard ide={ide} currentVersion={value.contextVersion} />
          </li>
        ))}
      </ul>
      {other.activity > 0 || other.denials > 0 ? (
        <p className={styles.note}>
          Outros nomes de ferramenta, que não são nenhuma das três acima:{' '}
          {plural(other.activity, 'consulta', 'consultas')} e {plural(other.denials, 'recusa', 'recusas')}.
        </p>
      ) : null}
      <p className={styles.note}>
        O nome da ferramenta é o que ela mesma declara ao se conectar; o Spock não tem como confirmar.
      </p>
      {value.limitations.length > 0 ? (
        <ul className={styles.limits} aria-label="O que este diagnóstico não enxerga">
          {value.limitations.map((limitation) => (
            <li key={limitation}>{limitation}</li>
          ))}
        </ul>
      ) : null}
    </div>
  );
}

function IdeCard({ ide, currentVersion }: { ide: IdeDiagnostic; currentVersion: string | null }) {
  const seen = ide.lastActivityAt !== null;
  const context = contextChip(ide.contextState);
  const configured = configuredChip(ide);
  return (
    <>
      <div className={styles.header}>
        <h3 className={styles.name}>{ide.name}</h3>
        <span className={styles.chips}>
          <StatusChip tone={configured.tone}>{configured.label}</StatusChip>
          {seen ? (
            <StatusChip tone={context.tone}>{context.label}</StatusChip>
          ) : (
            <StatusChip tone="neutral">Nunca vista</StatusChip>
          )}
        </span>
      </div>
      <dl className={styles.facts}>
        <div>
          <dt>Última atividade</dt>
          <dd>
            {seen
              ? `${formatEngineDate(ide.lastActivityAt!)}: ${activityLabel(ide)}`
              : 'Nunca consultou o Spock neste projeto'}
          </dd>
        </div>
        <div>
          <dt>Versão do contexto recebida</dt>
          <dd>{versionText(ide, currentVersion)}</dd>
        </div>
        {ide.endOfTurn ? (
          <div>
            <dt>Revisão ao encerrar</dt>
            <dd>{endOfTurnText(ide.endOfTurn)}</dd>
          </div>
        ) : null}
        <div>
          <dt>Recusas</dt>
          <dd>
            <DenialsText denials={ide.denials} />
          </dd>
        </div>
      </dl>
      {ide.divergences.length > 0 ? (
        <InlineNotice tone="warning" title="Divergências">
          <ul className={styles.divergences} aria-label={`Divergências de ${ide.name}`}>
            {ide.divergences.map((divergence) => (
              <li key={divergence.code}>
                <strong>{divergenceLabel(divergence.code)}</strong>: {divergence.message}
              </li>
            ))}
          </ul>
        </InlineNotice>
      ) : (
        <p className={styles.note}>Nenhuma divergência.</p>
      )}
      {(ide.capabilities?.length ?? 0) > 0 ? (
        <Disclosure summary={`Matriz de capacidades (${ide.capabilities!.length})`}>
          <ul className={styles.divergences} aria-label={`Capacidades de ${ide.name}`}>
            {ide.capabilities!.map((row) => (
              <li key={`${row.capability}-${row.surface ?? 'all'}`}>
                <strong>{row.capability}</strong>: {capabilitySupportLabel(row.support)}
                {row.note ? ` - ${row.note}` : ''}
              </li>
            ))}
          </ul>
        </Disclosure>
      ) : null}
    </>
  );
}

function versionText(ide: IdeDiagnostic, currentVersion: string | null): string {
  if (!ide.lastContextVersion) return 'Nenhuma recebida';
  if (ide.contextState === 'current') return `${ide.lastContextVersion} (a versão atual)`;
  if (ide.contextState === 'stale') {
    return currentVersion
      ? `${ide.lastContextVersion} (desatualizada; a atual é ${currentVersion})`
      : `${ide.lastContextVersion} (desatualizada)`;
  }
  return ide.lastContextVersion;
}

function DenialsText({ denials }: { denials: IdeDiagnostic['denials'] }) {
  if (denials.total === 0) return <>Nenhuma recusa</>;
  const top = mostFrequentDenial(denials.byCode);
  const details = [
    denials.lastAt ? `a última ${formatEngineDate(denials.lastAt)}` : null,
    denials.lastCode ? `motivo: ${denialLabel(denials.lastCode)}` : null
  ].filter((part) => part !== null);
  return (
    <>
      {plural(denials.total, 'recusa', 'recusas')}
      {details.length > 0 ? ` (${details.join(', ')})` : ''}
      {top ? `; mais frequente: ${denialLabel(top)}` : ''}
      {denials.byCode.length > 0 ? (
        <ul className={styles.codes} aria-label="Recusas por motivo">
          {denials.byCode.map((item) => (
            <li key={item.code}>
              {denialLabel(item.code)}: {item.count}
            </li>
          ))}
        </ul>
      ) : null}
    </>
  );
}
