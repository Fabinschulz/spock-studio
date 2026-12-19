import { RefreshButton } from '@/shared/components/ui/molecules';
import type { EngineClient } from '@/shared/api';
import { EmptyState, InlineNotice, InputField, PageSection, ResourceView, StatusChip } from '@/shared/components';
import { runningOn, useAction, useAsyncResource } from '@/shared/hooks';
import type { SharedConsumption, SharedView } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { Button, Checkbox, Disclosure } from '@mariliz/ui-kit';
import { useCallback, useState } from 'react';

import styles from '../../project-page.module.scss';
import {
  demoteShared,
  readSharedConsumption,
  readSharedLibrary,
  setSharedConsumption
} from '../../service/knowledge-registry-api';
import { kindLabel } from '../../domain/knowledge-registry-labels';

/**
 * A biblioteca é da pessoa, fora de qualquer projeto. Cada projeto só recebe o que valer para a stack dele, e só depois de
 * ligar o consumo aqui: o padrão é fechado. O nome do projeto de origem aparece nesta tela e nunca no contexto dos agentes.
 */
export function SharedLibrarySection({ client, projectId }: { client: EngineClient; projectId: string }) {
  const consumption = useAsyncResource(
    useCallback(() => readSharedConsumption(client, projectId), [client, projectId]),
    { keepPrevious: true }
  );
  const library = useAsyncResource(
    useCallback(() => readSharedLibrary(client), [client]),
    { keepPrevious: true }
  );
  const reload = () => {
    consumption.reload?.();
    library.reload?.();
  };

  return (
    <PageSection
      title="Biblioteca compartilhada"
      description="Conhecimento geral que você promoveu de um projeto e pode levar a outros da mesma stack."
      action={<RefreshButton label="Ler de novo" onClick={reload} />}
    >
      <ResourceView
        resource={consumption}
        loading="Lendo o consumo deste projeto…"
        fallbackError="Não foi possível ler o consumo da biblioteca."
      >
        {(value) => <Consumption client={client} projectId={projectId} consumption={value} onChange={reload} />}
      </ResourceView>
      <ResourceView
        resource={library}
        loading="Lendo a biblioteca…"
        fallbackError="Não foi possível ler a biblioteca compartilhada."
      >
        {(entries) => <Library client={client} entries={entries} projectId={projectId} onChange={reload} />}
      </ResourceView>
    </PageSection>
  );
}

function Consumption({
  client,
  projectId,
  consumption,
  onChange
}: {
  client: EngineClient;
  projectId: string;
  consumption: SharedConsumption;
  onChange: () => void;
}) {
  const action = useAction(onChange);
  const toggle = (enabled: boolean) =>
    action.run(
      () => setSharedConsumption(client, projectId, enabled),
      'Não foi possível mudar o consumo da biblioteca.',
      {
        success: () =>
          enabled
            ? 'Este projeto passa a receber conhecimento da biblioteca na próxima atualização do índice.'
            : 'Este projeto deixou de receber conhecimento da biblioteca.'
      }
    );

  return (
    <div>
      <Checkbox
        label="Receber conhecimento da minha biblioteca neste projeto"
        checked={consumption.enabled}
        disabled={action.busy}
        onChange={(_, next) => void toggle(next)}
      />
      <p className={styles.meta}>
        {consumption.stacks.length === 0
          ? 'O perfil deste projeto ainda não lista tecnologias; sem perfil, o projeto não recebe nada. Analise o projeto para liberar.'
          : `Stacks do projeto: ${consumption.stacks.join(', ')}. ${consumption.available} conhecimento(s) ativo(s) de outros projetos valem para elas.`}
        {consumption.enabled ? '' : ' Consumo fechado: nada da biblioteca chega ao contexto deste projeto.'}
      </p>
      {action.error ? <InlineNotice tone="danger">{action.error}</InlineNotice> : null}
      {action.notice ? <InlineNotice tone="success">{action.notice.text}</InlineNotice> : null}
    </div>
  );
}

function Library({
  client,
  projectId,
  entries,
  onChange
}: {
  client: EngineClient;
  projectId: string;
  entries: SharedView[];
  onChange: () => void;
}) {
  const action = useAction(onChange);
  const demote = (entry: SharedView, note: string) =>
    action.run(() => demoteShared(client, entry.id, note), 'Não foi possível despromover o conhecimento.', {
      target: entry.id,
      name: 'demote',
      success: () => `${entry.title} saiu da biblioteca. Os projetos o perdem na próxima atualização do índice.`
    });

  if (entries.length === 0) {
    return (
      <EmptyState>
        A biblioteca está vazia. Promova um padrão, um problema conhecido ou uma convenção aprovados, acima em
        “Conhecimento aprovado”. Regra de negócio é do projeto e não é promovida.
      </EmptyState>
    );
  }

  return (
    <>
      {action.error ? <InlineNotice tone="danger">{action.error}</InlineNotice> : null}
      <ul className={styles.rows} aria-label="Conhecimento da biblioteca">
        {entries.map((entry) => (
          <LibraryRow
            key={entry.id}
            entry={entry}
            thisProject={entry.sourceProjectId === projectId}
            busy={action.busy}
            running={runningOn(action.running, entry.id)}
            notice={action.notice?.target === entry.id ? action.notice.text : null}
            onDemote={(note) => demote(entry, note)}
          />
        ))}
      </ul>
    </>
  );
}

function LibraryRow({
  entry,
  thisProject,
  busy,
  running,
  notice,
  onDemote
}: {
  entry: SharedView;
  thisProject: boolean;
  busy: boolean;
  running: string | null;
  notice: string | null;
  onDemote: (note: string) => Promise<boolean>;
}) {
  const [note, setNote] = useState('');
  const active = entry.state === 'active';

  return (
    <li className={styles.row} aria-label={`Biblioteca ${entry.title}`}>
      <div>
        <span className={styles.rowHead}>
          <span className={styles.rowTitle}>{entry.title}</span>
          <span className={styles.meta}>{kindLabel(entry.kind)}</span>
          <StatusChip tone={active ? 'success' : 'neutral'}>{active ? 'Ativo' : 'Despromovido'}</StatusChip>
          {entry.technologies.map((id) => (
            <span key={id} className={styles.meta}>
              {id}
            </span>
          ))}
        </span>
        <br />
        <span>{entry.whatIs}</span>
        {active && entry.sourceState !== 'valid' ? (
          <>
            <br />
            <span className={styles.warning}>
              {entry.sourceState === null
                ? 'O registro de origem não pôde ser lido.'
                : `O conhecimento de origem agora está ${entry.sourceState === 'invalidated' ? 'invalidado' : 'superado'}.`}{' '}
              Considere despromover.
            </span>
          </>
        ) : null}
        <Disclosure summary="Detalhes">
          <p className={styles.meta}>Problema: {entry.problem}</p>
          <p className={styles.meta}>
            Usar quando: {entry.whenToUse} · Evitar quando: {entry.whenToAvoid}
          </p>
          <p className={styles.meta}>
            Promovido de {thisProject ? 'este projeto' : entry.sourceProject} em {formatEngineDate(entry.promotedAt)}
            {entry.demotedAt ? ` · despromovido em ${formatEngineDate(entry.demotedAt)}` : ''}
            {entry.note ? ` · ${entry.note}` : ''}
          </p>
        </Disclosure>
        {active ? (
          <Disclosure summary="Despromover">
            <div className={styles.meta}>
              <InputField
                label={`Nota para despromover ${entry.title} (opcional)`}
                size="small"
                fullWidth
                value={note}
                onChange={(event) => setNote(event.target.value)}
              />
              <Button
                type="button"
                variant="outlined"
                color="inherit"
                size="small"
                disabled={busy}
                onClick={() => void onDemote(note)}
              >
                {running === 'demote' ? 'Despromovendo…' : `Despromover ${entry.title}`}
              </Button>
            </div>
          </Disclosure>
        ) : null}
        {notice ? <InlineNotice tone="success">{notice}</InlineNotice> : null}
      </div>
    </li>
  );
}
