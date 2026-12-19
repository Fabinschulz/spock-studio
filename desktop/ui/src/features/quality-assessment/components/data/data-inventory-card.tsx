import type { EngineClient } from '@/shared/api';
import { InlineNotice, PageSection, StatusChip } from '@/shared/components';
import { useAction } from '@/shared/hooks';
import type { TestDataView } from '@/shared/schema';
import { formatEngineDate, plural } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';

import { dataReason, entryStateLabel, entryTone } from '../../domain/data-labels';
import { cleanUp } from '../../service/data-api';
import styles from '../common/common.module.scss';

interface DataInventoryCardProps {
  client: EngineClient;
  projectId: string;
  assessmentId: string;
  data: TestDataView;
  closed: boolean;
  onChanged: () => void;
}

/**
 * O que o Spock criou no banco de teste na última execução e o que já limpou. A limpeza roda sozinha ao fim da execução, mesmo
 * cancelada; o que ela não conseguiu apagar continua aqui, e esta tela apaga de novo. Só as linhas deste inventário são
 * apagadas, e nenhum valor de coluna é mostrado: só a tabela e a chave.
 */
export function DataInventoryCard({
  client,
  projectId,
  assessmentId,
  data,
  closed,
  onChanged
}: DataInventoryCardProps) {
  const action = useAction(onChanged);
  const { inventory } = data;
  if (!inventory) {
    return (
      <PageSection title="Inventário">
        <p className={styles.muted}>O Spock ainda não criou nenhuma linha nesta avaliação.</p>
      </PageSection>
    );
  }
  const unknown = inventory.entries.filter((entry) => entry.state === 'pending').length;

  return (
    <PageSection
      title="Inventário"
      action={<span className={styles.muted}>{`Começou ${formatEngineDate(inventory.startedAt)}`}</span>}
    >
      <div className={styles.counts}>
        <StatusChip>{plural(inventory.created, 'linha criada', 'linhas criadas')}</StatusChip>
        <StatusChip tone="success">{plural(inventory.cleaned, 'apagada', 'apagadas')}</StatusChip>
        <StatusChip tone={data.cleanable > 0 ? 'danger' : 'neutral'}>
          {data.cleanable > 0 ? `${plural(data.cleanable, 'ainda no banco', 'ainda no banco')}` : 'Nada ficou no banco'}
        </StatusChip>
        {unknown > 0 ? (
          <StatusChip tone="danger">{plural(unknown, 'de estado desconhecido', 'de estado desconhecido')}</StatusChip>
        ) : null}
      </div>
      {inventory.prepareCode ? (
        <InlineNotice tone="danger">
          {`A preparação parou: ${dataReason(inventory.prepareCode)} (${inventory.prepareCode}). Nenhum cenário rodou.`}
        </InlineNotice>
      ) : null}
      {inventory.cleanupCode ? (
        <InlineNotice tone="warning">
          {`A limpeza não terminou: ${dataReason(inventory.cleanupCode)} (${inventory.cleanupCode}). As linhas não apagadas continuam no banco de teste.`}
        </InlineNotice>
      ) : null}
      {unknown > 0 ? (
        <InlineNotice tone="warning">
          O Spock parou no meio de uma inserção e não sabe se essa linha existe. Ele não a apaga: confira no banco.
        </InlineNotice>
      ) : null}
      {inventory.entries.length > 0 ? (
        <div className={styles.tableWrap}>
          <table className={styles.table}>
            <caption className={styles.muted}>Linhas criadas pelo Spock</caption>
            <thead>
              <tr>
                <th scope="col">#</th>
                <th scope="col">Operação</th>
                <th scope="col">Tabela</th>
                <th scope="col">Chave</th>
                <th scope="col">Estado</th>
              </tr>
            </thead>
            <tbody>
              {inventory.entries.map((entry) => (
                <tr key={entry.seq}>
                  <td>{entry.seq}</td>
                  <td className={styles.mono}>{entry.opId}</td>
                  <td className={styles.mono}>{entry.table}</td>
                  <td className={styles.mono}>
                    {entry.key.length === 0 ? '-' : entry.key.map((part) => `${part.column}=${part.value}`).join(', ')}
                  </td>
                  <td>
                    <StatusChip tone={entryTone(entry.state)}>{entryStateLabel(entry.state)}</StatusChip>
                    {entry.code ? <span className={styles.muted}>{` ${entry.code}`}</span> : null}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      ) : null}
      {action.error ? <InlineNotice tone="danger">{action.error}</InlineNotice> : null}
      {action.notice ? <InlineNotice tone="success">{action.notice.text}</InlineNotice> : null}
      {data.cleanable > 0 ? (
        <>
          {data.writeCredentialRequired && !data.writeCredentials.provided ? (
            <InlineNotice tone="warning">
              Para apagar num banco de rede, informe de novo a credencial de escrita no cartão acima.
            </InlineNotice>
          ) : null}
          <div className={styles.actions}>
            <Button
              type="button"
              variant="contained"
              size="small"
              disabled={closed || action.busy}
              onClick={() =>
                void action.run(() => cleanUp(client, projectId, assessmentId), 'Não foi possível apagar as linhas.', {
                  success: (view) =>
                    view.cleanable === 0
                      ? 'Linhas apagadas do banco de teste.'
                      : `${plural(view.cleanable, 'linha continua', 'linhas continuam')} no banco de teste.`
                })
              }
            >
              {action.busy ? 'Apagando…' : 'Apagar as linhas do inventário'}
            </Button>
          </div>
        </>
      ) : null}
    </PageSection>
  );
}
