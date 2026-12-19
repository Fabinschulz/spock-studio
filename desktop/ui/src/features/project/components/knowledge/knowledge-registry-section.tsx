import { RefreshButton } from '@/shared/components/ui/molecules';
import type { EngineClient } from '@/shared/api';
import { AppIcon, EmptyPanel, InlineNotice, PageSection, ResourceView } from '@/shared/components';
import { useAction, useAsyncResource } from '@/shared/hooks';
import type { KnowledgeView, RepositoryFile } from '@/shared/schema';
import { useCallback, type ReactNode } from 'react';

import styles from '../../project-page.module.scss';
import {
  approveKnowledge,
  invalidateKnowledge,
  readRegistry,
  readRepositoryStatus,
  rejectKnowledge
} from '../../service/knowledge-registry-api';
import { KnowledgeProposeForm } from './knowledge-propose-form';
import { PublishToRepository, RepositoryFolder } from './knowledge-repository';
import { ClosedRow, CandidateRow, ValidRow, type RowActions } from './knowledge-registry-rows';
import { PromoteToLibrary } from '../shared-library/shared-library-promote';

/**
 * Revisão do conhecimento aprovado do projeto. Candidato nunca chega ao contexto: só o que a pessoa aprova aqui vira
 * `@knowledge/` para os agentes, e invalidar tira de lá sem apagar nada.
 */
export function KnowledgeRegistrySection({ client, projectId }: { client: EngineClient; projectId: string }) {
  const registry = useAsyncResource(
    useCallback(() => readRegistry(client, projectId), [client, projectId]),
    { keepPrevious: true }
  );
  // A pasta do repositório é um complemento: se a leitura falhar, o registro continua inteiro na tela.
  const repository = useAsyncResource(
    useCallback(() => readRepositoryStatus(client, projectId), [client, projectId]),
    { keepPrevious: true }
  );
  const reload = () => {
    registry.reload?.();
    repository.reload?.();
  };

  return (
    <PageSection
      title="Conhecimento aprovado"
      description="O que você confirmou sobre o projeto. Só o aprovado chega ao contexto dos agentes."
      action={<RefreshButton label="Ler de novo" onClick={reload} />}
    >
      <KnowledgeProposeForm client={client} projectId={projectId} onProposed={reload} />
      <ResourceView
        resource={registry}
        loading="Lendo o conhecimento aprovado…"
        fallbackError="Não foi possível ler o conhecimento aprovado."
      >
        {(entries) => (
          <Registry
            client={client}
            projectId={projectId}
            entries={entries}
            files={repository.status === 'ready' ? repository.value.files : []}
            onChange={reload}
          />
        )}
      </ResourceView>
      {repository.status === 'ready' ? (
        <RepositoryFolder client={client} projectId={projectId} status={repository.value} onChange={reload} />
      ) : null}
    </PageSection>
  );
}

function Registry({
  client,
  projectId,
  entries,
  files,
  onChange
}: {
  client: EngineClient;
  projectId: string;
  entries: KnowledgeView[];
  files: RepositoryFile[];
  onChange: () => void;
}) {
  const action = useAction(onChange);
  const byId = new Map(entries.map((entry) => [entry.id, entry]));
  const decide = (
    entry: KnowledgeView,
    name: 'approve' | 'reject' | 'invalidate',
    run: () => Promise<unknown>,
    done: string
  ) =>
    action.run(run, 'Não foi possível registrar a decisão.', {
      target: entry.id,
      name,
      success: () => `${entry.title}: ${done}`
    });
  const actions: RowActions = {
    busy: action.busy,
    running: action.running,
    notice: action.notice,
    approve: (entry, decision) =>
      decide(
        entry,
        'approve',
        () => approveKnowledge(client, projectId, entry.id, decision),
        'aprovado. Já vale como contexto.'
      ),
    reject: (entry, note) =>
      decide(
        entry,
        'reject',
        () => rejectKnowledge(client, projectId, entry.id, note),
        'recusado e guardado com a sua nota.'
      ),
    invalidate: (entry, note) =>
      decide(
        entry,
        'invalidate',
        () => invalidateKnowledge(client, projectId, entry.id, note),
        'invalidado e fora do contexto.'
      )
  };

  const candidates = entries.filter((entry) => entry.state === 'candidate');
  const valid = entries.filter((entry) => entry.state === 'valid');
  const closed = entries.filter((entry) => entry.state !== 'candidate' && entry.state !== 'valid');

  if (entries.length === 0) {
    return (
      <EmptyPanel
        icon={<AppIcon name="knowledge" size="inherit" />}
        title="Nenhum conhecimento registrado"
        steps={[
          'Registre um candidato no botão acima, ou espere o seu agente propor um.',
          'Revise o candidato: aprove, recuse ou invalide.',
          'Só o aprovado entra no contexto dos agentes.'
        ]}
      >
        Nenhum conhecimento registrado ainda. Registre um candidato acima, ou revise os que seu agente propuser: nada
        entra no contexto sem a sua aprovação.
      </EmptyPanel>
    );
  }

  return (
    <>
      {action.error ? <InlineNotice tone="danger">{action.error}</InlineNotice> : null}
      <Group title="Aguardando você" label="Candidatos" empty="Nenhum candidato esperando decisão.">
        {candidates.map((entry) => (
          <CandidateRow
            key={entry.id}
            entry={entry}
            conflicts={entry.conflictsWith
              .map((id) => byId.get(id))
              .filter((item): item is KnowledgeView => item !== undefined)}
            actions={actions}
          />
        ))}
      </Group>
      <Group title="Válidos" label="Conhecimento válido" empty="Nenhum conhecimento válido ainda.">
        {valid.map((entry) => (
          <ValidRow
            key={entry.id}
            entry={entry}
            actions={actions}
            extra={
              <>
                <PublishToRepository
                  client={client}
                  projectId={projectId}
                  entry={entry}
                  file={files.find((file) => file.entryId === entry.id)}
                  onChange={onChange}
                />
                {entry.kind === 'business-rule' ? null : (
                  <PromoteToLibrary client={client} projectId={projectId} entry={entry} onPromoted={onChange} />
                )}
              </>
            }
          />
        ))}
      </Group>
      {closed.length > 0 ? (
        <Group title="Fora de uso" label="Superados e invalidados" empty="">
          {closed.map((entry) => (
            <ClosedRow key={entry.id} entry={entry} />
          ))}
        </Group>
      ) : null}
    </>
  );
}

function Group({
  title,
  label,
  empty,
  children
}: {
  title: string;
  label: string;
  empty: string;
  children: ReactNode[];
}) {
  return (
    <>
      <h3 className={styles.subsection}>{title}</h3>
      {children.length === 0 ? (
        <p className={styles.meta}>{empty}</p>
      ) : (
        <ul className={styles.rows} aria-label={label}>
          {children}
        </ul>
      )}
    </>
  );
}
