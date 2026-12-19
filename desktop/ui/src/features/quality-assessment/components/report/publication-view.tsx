import { openExternalLink } from '@/shared/api';
import { InlineNotice, StatusChip } from '@/shared/components';
import type { Publication, PublicationBlock, PublicationItem } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';

import {
  formatBytes,
  imageStateLabel,
  itemKindLabel,
  itemStateLabel,
  itemTone,
  publicationStateLabel,
  publicationTone
} from '../../domain/publication';
import styles from './report.module.scss';
import commonStyles from '../common/common.module.scss';

/** O texto que o Jira recebe, bloco a bloco: a tela mostra o conteúdo exato, e não um resumo dele. */
function Body({ blocks }: { blocks: PublicationBlock[] }) {
  return (
    <div className={styles.publicationBody}>
      {blocks.map((block, index) => {
        if (block.kind === 'heading') return <h4 key={index}>{block.text}</h4>;
        if (block.kind === 'list') {
          return (
            <ul key={index}>
              {(block.items ?? []).map((line, lineIndex) => (
                <li key={lineIndex}>{line}</li>
              ))}
            </ul>
          );
        }
        return <p key={index}>{block.text}</p>;
      })}
    </div>
  );
}

function ItemView({ item, sent }: { item: PublicationItem; sent: boolean }) {
  const result = item.result;
  return (
    <li className={styles.publicationItem}>
      <div className={commonStyles.row}>
        <strong>{item.title}</strong>
        <StatusChip tone={itemTone(item.state)}>{itemStateLabel(item.state)}</StatusChip>
      </div>
      <p className={commonStyles.muted}>
        {itemKindLabel(item)}
        {item.issueType ? `, tipo ${item.issueType}` : ''}
        {item.labels.length > 0 ? `, etiqueta ${item.labels.join(', ')}` : ''}
      </p>
      {result?.key && result.url ? (
        <div className={commonStyles.row}>
          <span>{result.key}</span>
          <Button
            type="button"
            variant="text"
            size="small"
            aria-label={`Abrir ${result.key} no Jira`}
            onClick={() => void openExternalLink(result.url ?? '')}
          >
            Abrir no Jira
          </Button>
        </div>
      ) : null}
      {result?.message ? (
        <InlineNotice tone={item.state === 'duplicate' ? 'info' : 'danger'}>{result.message}</InlineNotice>
      ) : null}
      {item.redactions > 0 ? (
        <InlineNotice tone="warning">
          {item.redactions === 1
            ? 'Um trecho com cara de segredo foi omitido deste texto.'
            : `${item.redactions} trechos com cara de segredo foram omitidos deste texto.`}
        </InlineNotice>
      ) : null}
      <Body blocks={item.body} />
      {item.images.length > 0 ? (
        <ul className={commonStyles.list} aria-label={`Imagens de ${item.title}`}>
          {item.images.map((image) => (
            <li key={image.file} className={commonStyles.row}>
              <span className={commonStyles.mono}>{image.fileName}</span>
              <span className={commonStyles.muted}>{formatBytes(image.bytes)}</span>
              <StatusChip tone={image.state === 'sent' ? 'success' : image.state === 'failed' ? 'danger' : 'neutral'}>
                {sent || image.state !== 'pending' ? imageStateLabel(image.state) : 'Vai anexar'}
              </StatusChip>
            </li>
          ))}
        </ul>
      ) : null}
    </li>
  );
}

interface PublicationViewProps {
  publication: Publication;
  heading: string;
}

/** Uma publicação: a prévia, antes de confirmar, ou o que aconteceu depois. É a mesma vista, para o texto não mudar no meio. */
export function PublicationView({ publication, heading }: PublicationViewProps) {
  const sentAt = publication.finishedAt ?? publication.confirmedAt;
  return (
    <section className={styles.publication} aria-label={heading}>
      <div className={commonStyles.row}>
        <h3 className={styles.publicationHeading}>{heading}</h3>
        <StatusChip tone={publicationTone(publication.state)}>{publicationStateLabel(publication.state)}</StatusChip>
      </div>
      <p className={commonStyles.muted}>
        {`${publication.destination.site}, projeto ${publication.destination.projectKey}`}
        {publication.destination.taskKey ? `, tarefa ${publication.destination.taskKey}` : ''}
        {`. ${sentAt ? formatEngineDate(sentAt) : `Criada ${formatEngineDate(publication.createdAt)}`}.`}
      </p>
      {publication.message ? (
        <InlineNotice tone={publication.state === 'published' ? 'info' : 'danger'}>{publication.message}</InlineNotice>
      ) : null}
      {publication.warnings.map((warning) => (
        <InlineNotice key={warning} tone="warning">
          {warning}
        </InlineNotice>
      ))}
      <ol className={styles.publicationItems}>
        {publication.items.map((item) => (
          <ItemView key={item.id} item={item} sent={publication.confirmedAt !== null} />
        ))}
      </ol>
    </section>
  );
}
