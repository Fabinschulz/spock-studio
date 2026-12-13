import { errorMessage, type EngineClient } from '@/shared/api';
import { ErrorState, ScrollRegion, SkeletonList } from '@/shared/components/ui';
import type { AttachmentInsight } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';

import { useAttachmentInsight } from '../hooks/use-attachment-insights';
import styles from './attachment-insights-panel.module.scss';

interface InsightDetailsProps {
  client: EngineClient;
  projectId: string;
  taskKey: string;
  attachmentId: string;
}

/** A leitura completa de um anexo, carregada ao abrir: o texto extraído ou o que o modelo disse ter visto, sempre com o rótulo de origem. */
export function InsightDetails({ client, projectId, taskKey, attachmentId }: InsightDetailsProps) {
  const resource = useAttachmentInsight(client, projectId, taskKey, attachmentId);

  if (resource.status === 'loading') return <SkeletonList label="Abrindo a leitura…" rows={2} />;
  if (resource.status === 'error') {
    return (
      <ErrorState onRetry={resource.reload}>{errorMessage(resource.error, 'Não consegui abrir a leitura.')}</ErrorState>
    );
  }
  const insight = resource.value;
  if (!insight) return <p className={styles.muted}>Este anexo ainda não foi lido.</p>;

  return (
    <div className={styles.sections}>
      <p className={styles.muted}>
        {insight.label}
        {insight.model ? ` (${insight.provider ?? 'provedor'}, modelo ${insight.model})` : ''}, em{' '}
        {formatEngineDate(insight.createdAt)}.
      </p>
      {insight.secretsMasked > 0 ? (
        <p className={styles.muted}>
          {insight.secretsMasked} trecho{insight.secretsMasked === 1 ? '' : 's'} com cara de segredo foi
          {insight.secretsMasked === 1 ? '' : 'ram'} ocultado{insight.secretsMasked === 1 ? '' : 's'}.
        </p>
      ) : null}
      {insight.text ? <TextBody insight={insight} /> : null}
      {insight.vision ? <VisionBody reading={insight.vision} /> : null}
    </div>
  );
}

function TextBody({ insight }: { insight: AttachmentInsight }) {
  const text = insight.text;
  if (!text) return null;
  return (
    <>
      <ScrollRegion label="Texto extraído do arquivo">
        <pre className={styles.text}>{text.text}</pre>
      </ScrollRegion>
      <p className={styles.muted}>
        {text.pages > 0 ? `${text.pages} página${text.pages === 1 ? '' : 's'}; ` : ''}
        {text.chars} caracteres{text.truncated ? '; o texto foi cortado no limite do Spock' : ''}.
      </p>
    </>
  );
}

function VisionBody({ reading }: { reading: NonNullable<AttachmentInsight['vision']> }) {
  return (
    <>
      <p className={styles.detail}>Tipo de imagem: {reading.screenKind}</p>
      <Section
        title="Componentes"
        items={reading.components.map((c) => `${c.name} (${c.kind})${c.text ? `: ${c.text}` : ''}`)}
      />
      <Section
        title="Campos"
        items={reading.fields.map((f) => `${f.label} (${f.type})${f.value ? `: ${f.value}` : ''}`)}
      />
      <Section title="Estados" items={reading.states} />
      <Section title="Textos visíveis" items={reading.visibleTexts} />
      <Section title="Erros mostrados" items={reading.errors} />
      <Section title="Fluxo" items={reading.flow} />
      <Section title="Incertezas do modelo" items={reading.uncertainties} />
    </>
  );
}

function Section({ title, items }: { title: string; items: readonly string[] }) {
  if (items.length === 0) return null;
  return (
    <div>
      <p className={styles.sectionTitle}>{title}</p>
      <ul className={styles.bullets}>
        {items.map((item, index) => (
          <li key={`${index}-${item}`}>{item}</li>
        ))}
      </ul>
    </div>
  );
}
