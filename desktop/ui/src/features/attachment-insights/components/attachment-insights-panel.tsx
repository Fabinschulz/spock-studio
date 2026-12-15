import { errorMessage, type EngineClient } from '@/shared/api';
import { ErrorState, InlineNotice, SkeletonList, StatusChip } from '@/shared/components/ui';
import type { AttachmentRow, VisionAvailability } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useEffect, useId, useRef, useState } from 'react';

import { canRead, downloadChip, formatSize, needsReading, readingChip, unreadableReason } from '../domain/labels';
import { useAttachmentList } from '../hooks/use-attachment-insights';
import { downloadTicketAttachments, interpretAttachment, NoIntegrationError } from '../service/attachment-insights-api';
import { InsightDetails } from './insight-details';
import styles from './attachment-insights-panel.module.scss';

interface AttachmentInsightsPanelProps {
  client: EngineClient;
  projectId: string;
  /** A chave do ticket: toda leitura fica presa a ele. */
  taskKey: string;
  /** O provedor que trouxe o ticket (`jira`). Com ele, o painel oferece baixar os anexos que o Spock ainda não tem. */
  source?: string;
}

/**
 * Os anexos baixados do ticket e o que o Spock leu de cada um. Texto e PDF com texto são lidos no computador, sem modelo; uma imagem só vai a
 * um modelo com visão depois da confirmação da pessoa, que vê para qual provedor ela vai. A leitura de um modelo é rotulada como interpretação,
 * nunca como fato verificado. Nada é escrito no Jira.
 */
export function AttachmentInsightsPanel({ client, projectId, taskKey, source }: AttachmentInsightsPanelProps) {
  const titleId = useId();
  const resource = useAttachmentList(client, projectId, taskKey);
  const list = resource.status === 'ready' ? resource.value : null;
  const pending = list ? list.attachments.filter((row) => row.state === 'not_downloaded').length : 0;

  return (
    <section className={styles.panel} aria-labelledby={titleId} aria-busy={resource.status === 'loading'}>
      <p id={titleId} className={styles.title}>
        Anexos do ticket
      </p>
      {resource.status === 'loading' ? <SkeletonList label="Buscando os anexos do ticket…" rows={2} /> : null}
      {resource.status === 'error' ? (
        <ErrorState onRetry={resource.reload}>
          {errorMessage(resource.error, 'Não consegui ler os anexos deste ticket agora.')}
        </ErrorState>
      ) : null}
      {list && list.attachments.length === 0 ? (
        <p className={styles.muted}>Este ticket não tem anexos sincronizados.</p>
      ) : null}
      {source && pending > 0 ? (
        <DownloadAll
          client={client}
          projectId={projectId}
          taskKey={taskKey}
          source={source}
          pending={pending}
          onDone={resource.reload}
        />
      ) : null}
      {list && list.attachments.length > 0 ? (
        <ul className={styles.list} aria-label="Anexos do ticket">
          {list.attachments.map((row) => (
            <AttachmentItem
              key={row.id}
              row={row}
              vision={list.vision}
              client={client}
              projectId={projectId}
              taskKey={taskKey}
              onChanged={resource.reload}
            />
          ))}
        </ul>
      ) : null}
      {list && list.attachments.some((row) => row.reader === 'vision' && canRead(row)) && !list.vision.available ? (
        <p className={styles.muted}>
          {list.vision.reason ?? 'Nenhum modelo configurado lê imagens.'} As imagens seguem só com os metadados.
        </p>
      ) : null}
    </section>
  );
}

/**
 * O ticket diz que tem anexos e o Spock ainda não baixou nenhum: um botão só baixa os que faltam. Baixar traz o arquivo para este
 * computador (e o lê o próprio Spock depois); nada sai daqui e nada é escrito no Jira.
 */
function DownloadAll({
  client,
  projectId,
  taskKey,
  source,
  pending,
  onDone
}: {
  client: EngineClient;
  projectId: string;
  taskKey: string;
  source: string;
  pending: number;
  onDone: () => void;
}) {
  const [running, setRunning] = useState(false);
  const [failure, setFailure] = useState<string | null>(null);
  const mounted = useRef(true);
  useEffect(() => {
    mounted.current = true;
    return () => {
      mounted.current = false;
    };
  }, []);

  const download = async () => {
    setRunning(true);
    setFailure(null);
    try {
      await downloadTicketAttachments(client, { projectId, key: taskKey, source });
      if (mounted.current) onDone();
    } catch (error) {
      if (mounted.current) {
        setFailure(
          error instanceof NoIntegrationError
            ? error.message
            : errorMessage(error, 'Não consegui baixar os anexos agora.')
        );
      }
    } finally {
      if (mounted.current) setRunning(false);
    }
  };

  return (
    <div className={styles.actions}>
      <Button variant="outlined" size="small" disabled={running} onClick={() => void download()}>
        {running ? 'Baixando…' : pending === 1 ? 'Baixar o anexo' : `Baixar os ${pending} anexos`}
      </Button>
      {running ? (
        <span role="status" className={styles.muted}>
          Baixando do {source}…
        </span>
      ) : null}
      {failure ? <InlineNotice tone="danger">{failure}</InlineNotice> : null}
    </div>
  );
}

type Phase = 'idle' | 'confirming' | 'running';

interface Outcome {
  tone: 'info' | 'warning' | 'danger';
  text: string;
}

function AttachmentItem({
  row,
  vision,
  client,
  projectId,
  taskKey,
  onChanged
}: {
  row: AttachmentRow;
  vision: VisionAvailability;
  client: EngineClient;
  projectId: string;
  taskKey: string;
  onChanged: () => void;
}) {
  const [phase, setPhase] = useState<Phase>('idle');
  const [outcome, setOutcome] = useState<Outcome | null>(null);
  const [showing, setShowing] = useState(false);
  const mounted = useRef(true);
  useEffect(() => {
    mounted.current = true;
    return () => {
      mounted.current = false;
    };
  }, []);

  const download = downloadChip(row);
  const reading = readingChip(row);
  const isImage = row.reader === 'vision';
  const blocked = unreadableReason(row);
  const target = vision.available ? vision : null;

  const run = async (confirmed: boolean) => {
    setPhase('running');
    setOutcome(null);
    try {
      const result = await interpretAttachment(client, {
        projectId,
        key: taskKey,
        attachmentId: row.id,
        ...(confirmed && target?.provider ? { confirmImageUpload: true, provider: target.provider } : {})
      });
      if (!mounted.current) return;
      if (result.status !== 'ready') {
        setOutcome({
          tone: result.status === 'failed' ? 'danger' : 'warning',
          text: result.reason ?? 'O anexo não pôde ser lido.'
        });
      }
      setShowing(false);
      onChanged();
    } catch (error) {
      if (!mounted.current) return;
      setOutcome({ tone: 'danger', text: errorMessage(error, 'Não consegui ler este anexo agora.') });
      onChanged();
    } finally {
      if (mounted.current) setPhase('idle');
    }
  };

  return (
    <li className={styles.item}>
      <span className={styles.head}>
        <span className={styles.name}>{row.name}</span>
        <span className={styles.muted}>{formatSize(row.size)}</span>
        <StatusChip tone={download.tone}>{download.label}</StatusChip>
        {reading ? <StatusChip tone={reading.tone}>{reading.label}</StatusChip> : null}
      </span>

      {blocked ? <p className={styles.detail}>{blocked}</p> : null}
      {row.stale ? (
        <p className={styles.detail}>
          O arquivo mudou depois da última leitura: leia de novo para valer para este ticket.
        </p>
      ) : null}
      {row.insight && !row.stale ? (
        <>
          <p className={styles.muted}>{row.insight.label}</p>
          {row.insight.status === 'ready' && row.insight.summary ? (
            <p className={styles.summary}>{row.insight.summary}</p>
          ) : null}
          {row.insight.status === 'unavailable' && row.insight.reason ? (
            <p className={styles.detail}>{row.insight.reason}</p>
          ) : null}
        </>
      ) : null}

      {phase === 'running' ? (
        <p role="status" className={styles.muted}>
          {isImage ? 'Interpretando a imagem com o modelo… pode levar até um minuto e meio.' : 'Lendo o arquivo…'}
        </p>
      ) : null}
      {outcome ? <InlineNotice tone={outcome.tone}>{outcome.text}</InlineNotice> : null}

      {phase === 'confirming' && target ? (
        <PrivacyConfirm
          name={row.name}
          size={row.size}
          provider={target.providerName ?? target.provider ?? 'o provedor'}
          model={target.model}
          onCancel={() => setPhase('idle')}
          onConfirm={() => void run(true)}
        />
      ) : null}

      <div className={styles.actions}>
        {canRead(row) && phase !== 'confirming' && needsReading(row) && !isImage ? (
          <Button
            variant="outlined"
            size="small"
            disabled={phase === 'running'}
            onClick={() => void run(false)}
            aria-label={`Ler o texto de ${row.name}`}
          >
            Ler o texto
          </Button>
        ) : null}
        {canRead(row) &&
        isImage &&
        target &&
        phase !== 'confirming' &&
        (needsReading(row) || row.insight?.status === 'ready') ? (
          <Button
            variant="outlined"
            size="small"
            disabled={phase === 'running'}
            onClick={() => setPhase('confirming')}
            aria-label={`${needsReading(row) ? 'Interpretar' : 'Interpretar de novo'} ${row.name} com o modelo`}
          >
            {needsReading(row) ? 'Interpretar com o modelo' : 'Interpretar de novo'}
          </Button>
        ) : null}
        {row.insight && !row.stale && row.insight.status === 'ready' ? (
          <Button
            variant="text"
            size="small"
            aria-expanded={showing}
            onClick={() => setShowing((open) => !open)}
            aria-label={`${showing ? 'Esconder' : 'Ver'} a leitura completa de ${row.name}`}
          >
            {showing ? 'Esconder a leitura' : 'Ver a leitura completa'}
          </Button>
        ) : null}
      </div>

      {showing && row.insight ? (
        <InsightDetails client={client} projectId={projectId} taskKey={taskKey} attachmentId={row.id} />
      ) : null}
    </li>
  );
}

/** O aviso de privacidade: diz o que sai do computador, para onde e quanto, e começa pela opção segura. */
function PrivacyConfirm({
  name,
  size,
  provider,
  model,
  onCancel,
  onConfirm
}: {
  name: string;
  size: number;
  provider: string;
  model: string | null;
  onCancel: () => void;
  onConfirm: () => void;
}) {
  const group = useRef<HTMLDivElement>(null);
  const cancel = useRef<HTMLButtonElement>(null);

  useEffect(() => {
    const opener = document.activeElement;
    cancel.current?.focus();
    return () => {
      if (opener instanceof HTMLElement && opener.isConnected) opener.focus();
    };
  }, []);

  useEffect(() => {
    const element = group.current;
    if (!element) return;
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') onCancel();
    };
    element.addEventListener('keydown', onKeyDown);
    return () => element.removeEventListener('keydown', onKeyDown);
  }, [onCancel]);

  return (
    <div ref={group} className={styles.confirm} role="group" aria-label="Confirmar o envio da imagem ao modelo">
      <p className={styles.detail}>
        Interpretar esta imagem a envia ao <strong>{provider}</strong>
        {model ? ` (modelo ${model})` : ''}. O arquivo <strong>{name}</strong> ({formatSize(size)}) sai deste computador
        e passa a valer a política desse provedor. A imagem pode mostrar dados sensíveis: o Spock mascara segredos
        óbvios na resposta, não na imagem enviada. A resposta é interpretação do modelo, não fato verificado, e nada é
        escrito no Jira.
      </p>
      <div className={styles.actions}>
        <Button ref={cancel} type="button" variant="outlined" onClick={onCancel}>
          Cancelar
        </Button>
        <Button type="button" variant="contained" onClick={onConfirm}>
          Enviar a imagem ao {provider}
        </Button>
      </div>
    </div>
  );
}
