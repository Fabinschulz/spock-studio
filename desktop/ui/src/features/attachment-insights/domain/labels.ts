import type { Tone } from '@/shared/components/ui';
import type { AttachmentRow } from '@/shared/schema';

export function formatSize(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(0)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

/** O download (EP-1): o que o Spock tem do arquivo. */
export function downloadChip(row: AttachmentRow): { label: string; tone: Tone } {
  if (row.state === 'downloaded') return { label: 'Baixado', tone: 'success' };
  if (row.state === 'refused') return { label: 'Não baixado', tone: 'warning' };
  if (row.state === 'failed') return { label: 'Falha ao baixar', tone: 'danger' };
  return { label: 'Ainda não baixado', tone: 'neutral' };
}

/** A leitura: nunca apresenta a interpretação de um modelo como fato. */
export function readingChip(row: AttachmentRow): { label: string; tone: Tone } | null {
  const { insight } = row;
  if (!insight) return null;
  if (row.stale) return { label: 'Leitura desatualizada', tone: 'warning' };
  if (insight.status === 'unavailable') return { label: 'Sem texto para ler', tone: 'warning' };
  return insight.kind === 'vision'
    ? { label: 'Interpretado por modelo', tone: 'info' }
    : { label: 'Texto extraído', tone: 'success' };
}

export function canRead(row: AttachmentRow): boolean {
  return row.state === 'downloaded' && row.reader !== null;
}

/** Quando refazer a leitura vale a pena: nada lido, ou o arquivo mudou depois dela. */
export function needsReading(row: AttachmentRow): boolean {
  return canRead(row) && (row.insight === null || row.stale);
}

/** Por que o arquivo não tem leitura, quando a pessoa não pode fazer nada a respeito aqui. */
export function unreadableReason(row: AttachmentRow): string | null {
  if (row.state !== 'downloaded')
    return (
      row.reason ?? 'O Spock ainda não baixou este anexo: use o botão de baixar acima para trazê-lo a este computador.'
    );
  if (row.reader === null) {
    return 'Este tipo de arquivo não tem leitor. O Spock lê imagem (por modelo, com a sua confirmação), PDF com texto, texto, markdown, CSV, JSON e log.';
  }
  return null;
}
