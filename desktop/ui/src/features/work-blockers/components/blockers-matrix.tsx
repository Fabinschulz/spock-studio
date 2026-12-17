import { openExternalLink } from '@/shared/api';
import { Disclosure, InlineNotice, LinkButton, StatusChip } from '@/shared/components/ui';
import type { BlockerItem, BlockerReport } from '@/shared/schema';

import {
  CATEGORY,
  IMPACT,
  SOURCE_STATE,
  safeHref,
  scopeTitle,
  sourceLabel,
  statusLabel,
  whereOf
} from '../domain/labels';
import styles from './blockers-matrix.module.scss';

/** O que veio de documento, tarefa ou revisão é texto de terceiros: vai como texto puro e nunca como marcação. */
function ItemRow({ item }: { item: BlockerItem }) {
  const category = CATEGORY[item.category];
  const impact = IMPACT[item.impact];
  const href = safeHref(item.evidence.url);
  return (
    <tr>
      <th scope="row" className={styles.item}>
        <span className={styles.title}>{item.title}</span>
        <StatusChip tone={category.tone}>{category.label}</StatusChip>
      </th>
      <td>
        {sourceLabel(item)}
        <span className={styles.where}>{whereOf(item)}</span>
        {href ? <LinkButton onClick={() => void openExternalLink(href)}>Abrir</LinkButton> : null}
      </td>
      <td>{statusLabel(item.status)}</td>
      <td>
        <StatusChip tone={impact.tone}>{impact.label}</StatusChip>
      </td>
      <td>
        {item.nextAction}
        <Disclosure summary="Evidência">
          <p className={styles.excerpt}>{item.evidence.excerpt}</p>
        </Disclosure>
      </td>
    </tr>
  );
}

function Counts({ report }: { report: BlockerReport }) {
  const { counts } = report;
  const entries = [
    [counts.confirmedBlocks, 'bloqueio confirmado', 'bloqueios confirmados'],
    [counts.pendingDependencies, 'dependência pendente', 'dependências pendentes'],
    [counts.validationsNotRun, 'validação não executada', 'validações não executadas'],
    [counts.risks, 'risco', 'riscos'],
    [counts.insufficientInfo, 'lacuna de informação', 'lacunas de informação']
  ] as const;
  const shown = entries.filter(([count]) => count > 0);
  if (shown.length === 0) return null;
  return (
    <ul className={styles.counts} aria-label="Resumo por categoria">
      {shown.map(([count, one, many]) => (
        <li key={one}>
          <strong>{count}</strong> {count === 1 ? one : many}
        </li>
      ))}
    </ul>
  );
}

/**
 * A matriz de bloqueantes: o que impede o trabalho, de onde veio, em que estado está, quanto pesa e o que fazer. Mostra também o que o
 * Spock consultou e o que não conseguiu ler, porque "nada encontrado" só vale para as fontes que foram lidas.
 */
export function BlockersMatrix({ report }: { report: BlockerReport }) {
  return (
    <div className={styles.matrix}>
      <p className={styles.scope}>
        <strong>{scopeTitle(report)}</strong>
        {report.context.task ? ` · tarefa ${report.context.task.key}` : ''}
      </p>
      <Counts report={report} />
      {report.items.length === 0 ? (
        <InlineNotice tone="success" title="Nenhum bloqueio nem pendência nas fontes consultadas">
          Confira abaixo o que foi consultado: uma fonte que não pôde ser lida não entra nessa conclusão.
        </InlineNotice>
      ) : (
        <div className={styles.wrap}>
          <table className={styles.table} aria-label="Bloqueantes e pendências">
            <thead>
              <tr>
                <th scope="col">Item</th>
                <th scope="col">Origem</th>
                <th scope="col">Estado</th>
                <th scope="col">Impacto</th>
                <th scope="col">Ação necessária</th>
              </tr>
            </thead>
            <tbody>
              {report.items.map((item) => (
                <ItemRow key={item.id} item={item} />
              ))}
            </tbody>
          </table>
        </div>
      )}
      {report.otherInProject > 0 ? (
        <p className={styles.note}>
          Mais {report.otherInProject} {report.otherInProject === 1 ? 'item do projeto' : 'itens do projeto'} sem
          ligação com esta atividade ficaram de fora da lista.
        </p>
      ) : null}
      {report.context.gaps.map((gap) => (
        <InlineNotice key={gap.code} tone="warning" title="Não foi possível determinar">
          {gap.message}
        </InlineNotice>
      ))}
      <Disclosure summary="Fontes consultadas">
        <ul className={styles.sources}>
          {report.sources.map((source) => (
            <li key={source.id}>
              <strong>{source.label}</strong>: {SOURCE_STATE[source.state]}
              {source.detail ? ` · ${source.detail}` : ''}
              {source.found > 0 ? ` · ${source.found} ${source.found === 1 ? 'item' : 'itens'}` : ''}
            </li>
          ))}
          {report.limitations.map((limitation) => (
            <li key={limitation} className={styles.limitation}>
              {limitation}
            </li>
          ))}
        </ul>
      </Disclosure>
    </div>
  );
}
