import type { EngineClient } from '@/shared/api';
import { Disclosure, InlineNotice, InputField, ResourceView, SelectInput, StatusBadge } from '@/shared/components';
import { useAction, useAsyncResource } from '@/shared/hooks';
import {
  DECISION_LIMITS,
  DESTINATION_LIMITS,
  type DestinationEntry,
  type DestinationOptions,
  type ModernizationDestination
} from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useCallback, useState } from 'react';

import {
  OTHER,
  type DestinationDraft,
  type DestinationVersionDraft,
  dayLabel,
  destinationDraftMissing,
  destinationRequest,
  emptyDestinationDraft,
  emptyVersionDraft,
  lineOptionLabel
} from '../../domain/destination';
import { readDestination, recordDestination } from '../../service/project-api';
import { DestinationDetails } from './destination-details';
import { SUPPORT_ICON } from './modernization-labels';
import styles from './modernization.module.scss';

/**
 * Para onde a modernização vai. A pessoa escolhe a linha e escreve a justificativa; canal, suporte e fim de suporte
 * o motor lê no catálogo embutido. Registrar de novo cria outra decisão, que aponta para a anterior: nada é editado.
 */
export function DestinationPanel({ client, projectId }: { client: EngineClient; projectId: string }) {
  const destination = useAsyncResource(
    useCallback(() => readDestination(client, projectId), [client, projectId]),
    { keepPrevious: true }
  );

  return (
    <section className={styles.group} aria-label="Decisão do destino">
      <div className={styles.groupHead}>
        <h3 className={styles.groupTitle}>Decisão do destino</h3>
        <span className={styles.groupHint}>Versão candidata, suporte lido do catálogo e o que foi descartado</span>
      </div>
      <ResourceView
        resource={destination}
        loading="Lendo a decisão do destino…"
        fallbackError="Não foi possível ler a decisão do destino."
      >
        {(value) => (
          <DestinationView client={client} projectId={projectId} value={value} onChange={destination.reload} />
        )}
      </ResourceView>
    </section>
  );
}

function DestinationView({
  client,
  projectId,
  value,
  onChange
}: {
  client: EngineClient;
  projectId: string;
  value: ModernizationDestination;
  onChange: () => void;
}) {
  const action = useAction(onChange);
  const [editing, setEditing] = useState(false);
  const { current, previous } = value;

  const record = async (draft: DestinationDraft) => {
    const recorded = await action.run(
      () => recordDestination(client, projectId, destinationRequest(draft)),
      'Não foi possível registrar a decisão do destino.',
      {
        success: (result) =>
          `Decisão do destino registrada como ${result.decisionId}.` +
          (current ? ` A anterior (${current.id}) continua no histórico, marcada como substituída.` : '') +
          (result.redacted ? ' Um trecho com cara de segredo foi trocado por uma marca antes de gravar.' : '')
      }
    );
    if (recorded) setEditing(false);
  };

  return (
    <div className={styles.stack}>
      {current ? (
        <div className={styles.group}>
          <div className={styles.headMain}>
            <StatusBadge tone="success" icon={SUPPORT_ICON.success}>
              Vigente
            </StatusBadge>
            <p className={styles.goal}>{current.title}</p>
            <EntryMeta entry={current} />
          </div>
          <p className={styles.rationale}>Justificativa: {current.rationale ?? 'Sem dado'}</p>
          <DestinationDetails destination={current.destination} />
        </div>
      ) : (
        <p className={styles.lead}>
          Nenhuma decisão do destino registrada: o destino desta modernização é Sem dado. A versão mais recente não é
          presumida; quem decide escolhe a linha e diz por quê.
        </p>
      )}

      {action.notice ? <InlineNotice tone="success">{action.notice.text}</InlineNotice> : null}
      {action.error ? <InlineNotice tone="danger">{action.error}</InlineNotice> : null}

      {editing ? (
        <DestinationForm
          options={value.options}
          replaces={current?.id ?? null}
          busy={action.busy}
          onSubmit={record}
          onCancel={() => setEditing(false)}
        />
      ) : (
        <div className={styles.decideActions}>
          <Button type="button" variant="outlined" onClick={() => setEditing(true)}>
            {current ? 'Registrar nova decisão (substitui a atual)' : 'Registrar a decisão do destino'}
          </Button>
        </div>
      )}

      {previous.length > 0 ? (
        <Disclosure summary={`Decisões anteriores (${value.previousTotal})`}>
          <div className={styles.stack}>
            {previous.map((entry) => (
              <div key={entry.id} className={`${styles.group} ${styles.entry}`}>
                <div className={styles.headMain}>
                  <StatusBadge tone="neutral" icon={SUPPORT_ICON.neutral} variant="label">
                    Substituída por {entry.supersededBy ?? 'Sem dado'}
                  </StatusBadge>
                  <p className={styles.goal}>{entry.title}</p>
                  <EntryMeta entry={entry} />
                </div>
                <p className={styles.rationale}>Justificativa: {entry.rationale ?? 'Sem dado'}</p>
                <DestinationDetails destination={entry.destination} />
              </div>
            ))}
            {value.previousTotal > previous.length ? (
              <p className={styles.lead}>
                Mostrando as {previous.length} mais recentes de {value.previousTotal}; as demais estão em Decisões
                registradas.
              </p>
            ) : null}
          </div>
        </Disclosure>
      ) : null}
    </div>
  );
}

function EntryMeta({ entry }: { entry: DestinationEntry }) {
  return (
    <p className={styles.path}>
      {entry.id} · registrada <time dateTime={entry.recordedAt}>{formatEngineDate(entry.recordedAt)}</time>
      {entry.supersedes ? ` · substitui ${entry.supersedes}` : ''}
    </p>
  );
}

function DestinationForm({
  options,
  replaces,
  busy,
  onSubmit,
  onCancel
}: {
  options: DestinationOptions;
  replaces: string | null;
  busy: boolean;
  onSubmit: (draft: DestinationDraft) => void;
  onCancel: () => void;
}) {
  const [draft, setDraft] = useState(emptyDestinationDraft);
  const missing = destinationDraftMissing(draft);
  const patch = (change: Partial<DestinationDraft>) => setDraft((current) => ({ ...current, ...change }));
  const patchVersion = (index: number, change: Partial<DestinationVersionDraft>) =>
    patch({ versions: draft.versions.map((version, at) => (at === index ? { ...version, ...change } : version)) });
  const patchDiscarded = (index: number, change: Partial<DestinationDraft['discarded'][number]>) =>
    patch({ discarded: draft.discarded.map((item, at) => (at === index ? { ...item, ...change } : item)) });

  return (
    <form
      className={styles.stack}
      aria-label="Registrar a decisão do destino"
      onSubmit={(event) => {
        event.preventDefault();
        if (missing.length === 0) onSubmit(draft);
      }}
    >
      <fieldset className={styles.fieldset}>
        <legend>Versões candidatas</legend>
        <p className={styles.lead}>
          Uma linha por tecnologia. Canal, suporte e fim de suporte vêm do catálogo de versões de{' '}
          {dayLabel(options.catalogGeneratedAt)}, sem consulta à rede; fora do catálogo ficam como Sem dado.
        </p>
        {draft.versions.map((version, index) => (
          <VersionRow
            key={index}
            position={index + 1}
            version={version}
            options={options}
            busy={busy}
            removable={draft.versions.length > 1}
            onChange={(change) => patchVersion(index, change)}
            onRemove={() => patch({ versions: draft.versions.filter((_, at) => at !== index) })}
          />
        ))}
        {draft.versions.length < DESTINATION_LIMITS.versions ? (
          <div className={styles.decideActions}>
            <Button
              type="button"
              variant="outlined"
              color="inherit"
              size="small"
              disabled={busy}
              onClick={() => patch({ versions: [...draft.versions, emptyVersionDraft()] })}
            >
              Adicionar tecnologia
            </Button>
          </div>
        ) : null}
      </fieldset>

      <fieldset className={styles.fieldset}>
        <legend>Restrições operacionais (opcionais)</legend>
        <div className={styles.fieldGrid}>
          <InputField
            label="Banco"
            size="small"
            fullWidth
            disabled={busy}
            value={draft.database}
            onChange={(event) => patch({ database: event.target.value })}
            slotProps={{ htmlInput: { maxLength: DESTINATION_LIMITS.constraint } }}
          />
          <InputField
            label="Hospedagem"
            size="small"
            fullWidth
            disabled={busy}
            value={draft.hosting}
            onChange={(event) => patch({ hosting: event.target.value })}
            slotProps={{ htmlInput: { maxLength: DESTINATION_LIMITS.constraint } }}
          />
          <InputField
            label="Pipeline"
            size="small"
            fullWidth
            disabled={busy}
            value={draft.pipeline}
            onChange={(event) => patch({ pipeline: event.target.value })}
            slotProps={{ htmlInput: { maxLength: DESTINATION_LIMITS.constraint } }}
          />
        </div>
      </fieldset>

      <fieldset className={styles.fieldset}>
        <legend>Alternativas descartadas (opcionais)</legend>
        {draft.discarded.map((item, index) => (
          <div key={index} className={styles.destinationRow}>
            <InputField
              label={`Alternativa descartada ${index + 1}`}
              size="small"
              fullWidth
              disabled={busy}
              value={item.option}
              onChange={(event) => patchDiscarded(index, { option: event.target.value })}
              slotProps={{ htmlInput: { maxLength: DESTINATION_LIMITS.option } }}
            />
            <InputField
              label={`Motivo de descartar a alternativa ${index + 1}`}
              size="small"
              fullWidth
              disabled={busy}
              value={item.reason}
              onChange={(event) => patchDiscarded(index, { reason: event.target.value })}
              slotProps={{ htmlInput: { maxLength: DESTINATION_LIMITS.reason } }}
            />
            <Button
              type="button"
              variant="outlined"
              color="inherit"
              size="small"
              disabled={busy}
              aria-label={`Remover a alternativa descartada ${index + 1}`}
              onClick={() => patch({ discarded: draft.discarded.filter((_, at) => at !== index) })}
            >
              Remover
            </Button>
          </div>
        ))}
        {draft.discarded.length < DESTINATION_LIMITS.discarded ? (
          <div className={styles.decideActions}>
            <Button
              type="button"
              variant="outlined"
              color="inherit"
              size="small"
              disabled={busy}
              onClick={() => patch({ discarded: [...draft.discarded, { option: '', reason: '' }] })}
            >
              Adicionar alternativa descartada
            </Button>
          </div>
        ) : null}
      </fieldset>

      <SelectInput
        label="Projeto de destino"
        fullWidth
        disabled={busy}
        value={draft.projectId}
        onChange={(event) => patch({ projectId: String(event.target.value) })}
        options={[
          { label: 'Ainda não existe', value: '' },
          ...options.projects.map((project) => ({ label: project.name, value: project.projectId }))
        ]}
      />

      <InputField
        label="Justificativa"
        helperText="Obrigatória: por que esta linha, e não outra. A versão mais recente não é presumida."
        multiline
        minRows={2}
        fullWidth
        required
        disabled={busy}
        value={draft.rationale}
        onChange={(event) => patch({ rationale: event.target.value })}
        slotProps={{ htmlInput: { maxLength: DECISION_LIMITS.rationale } }}
      />

      {missing.length > 0 ? (
        <ul className={styles.plainList} aria-label="O que falta para registrar">
          {missing.map((item) => (
            <li key={item} className={styles.lead}>
              {item}
            </li>
          ))}
        </ul>
      ) : null}

      <p className={styles.lead}>
        {replaces
          ? `Registrar cria uma decisão nova que substitui ${replaces}. A anterior não é editada nem apagada.`
          : 'Registrar cria a decisão nas decisões do projeto. Ela não é editada depois: para mudar, registra-se outra.'}
      </p>
      <div className={styles.decideActions}>
        <Button type="submit" variant="contained" disabled={busy || missing.length > 0}>
          {busy ? 'Registrando…' : 'Registrar decisão'}
        </Button>
        <Button type="button" variant="outlined" color="inherit" disabled={busy} onClick={onCancel}>
          Cancelar
        </Button>
      </div>
    </form>
  );
}

function VersionRow({
  position,
  version,
  options,
  busy,
  removable,
  onChange,
  onRemove
}: {
  position: number;
  version: DestinationVersionDraft;
  options: DestinationOptions;
  busy: boolean;
  removable: boolean;
  onChange: (change: Partial<DestinationVersionDraft>) => void;
  onRemove: () => void;
}) {
  const technology = options.technologies.find((item) => item.id === version.technology);
  const written = version.technology === OTHER || version.line === OTHER;

  return (
    <div className={styles.destinationRow}>
      <div className={styles.decide}>
        <SelectInput
          label={`Tecnologia ${position}`}
          fullWidth
          disabled={busy}
          value={version.technology}
          onChange={(event) => onChange({ technology: String(event.target.value), line: '', otherLine: '' })}
          options={[
            ...options.technologies.map((item) => ({ label: item.name, value: item.id })),
            { label: 'Outra, fora do catálogo', value: OTHER }
          ]}
        />
        {version.technology === OTHER ? (
          <InputField
            label={`Nome da tecnologia ${position}`}
            size="small"
            fullWidth
            disabled={busy}
            value={version.otherTechnology}
            onChange={(event) => onChange({ otherTechnology: event.target.value })}
            slotProps={{ htmlInput: { maxLength: DESTINATION_LIMITS.technology } }}
          />
        ) : null}
      </div>
      <div className={styles.decide}>
        {technology ? (
          <SelectInput
            label={`Linha candidata ${position}`}
            fullWidth
            disabled={busy}
            value={version.line}
            onChange={(event) => onChange({ line: String(event.target.value) })}
            options={[
              ...technology.lines.map((line) => ({ label: lineOptionLabel(technology, line), value: line.cycle })),
              { label: 'Outra linha, fora do catálogo', value: OTHER }
            ]}
          />
        ) : null}
        {written ? (
          <InputField
            label={`Versão candidata ${position}`}
            size="small"
            fullWidth
            disabled={busy}
            value={version.otherLine}
            onChange={(event) => onChange({ otherLine: event.target.value })}
            slotProps={{ htmlInput: { maxLength: DESTINATION_LIMITS.version } }}
          />
        ) : null}
      </div>
      {removable ? (
        <Button
          type="button"
          variant="outlined"
          color="inherit"
          size="small"
          disabled={busy}
          aria-label={`Remover a tecnologia ${position}`}
          onClick={onRemove}
        >
          Remover
        </Button>
      ) : null}
    </div>
  );
}
