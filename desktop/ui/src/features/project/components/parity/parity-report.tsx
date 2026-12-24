import { Disclosure, MetricGrid, MetricItem, StatusBadge } from '@/shared/components';
import type { ParityReport, ParitySummary } from '@/shared/schema';

import { SUPPORT_ICON } from '../modernization/modernization-labels';
import shared from '../modernization/modernization.module.scss';
import {
  NO_DATA,
  PARITY_STATE,
  STATES_WITH_VALIDATION,
  capabilityKindLabel,
  capabilityName,
  confidenceLabel,
  sustainedByLabel,
  type ParityReach
} from '../../domain/parity';
import styles from './parity.module.scss';

const NOT_APPLICABLE = 'Não se aplica';

/**
 * O relatório do par: contagens de funcionalidades do legado por estado, por evidência e por menor classe. Não há percentual
 * de migração nem total "migrado": somar estados diferentes num número só esconderia o que falta.
 */
export function ParityReportPanel({ summary, reach }: { summary: ParitySummary; reach: ParityReach }) {
  const needsReview = summary.byState.find((count) => count.state === 'needs_human_validation')?.total ?? 0;

  return (
    <section className={shared.group} aria-label="Relatório da paridade">
      <div className={shared.groupHead}>
        <h3 className={shared.groupTitle}>Relatório</h3>
        <span className={shared.groupHint}>Contagens de funcionalidades do legado, sem percentual de migração</span>
      </div>

      <MetricGrid aria-label="Resumo da paridade" density="compact">
        <MetricItem label="Funcionalidades do legado" value={summary.capabilities} hint="Lidas no índice do legado" />
        <MetricItem
          label="Necessitam validação humana"
          value={needsReview}
          tone={needsReview > 0 ? 'warning' : 'neutral'}
          hint="A evidência não decide"
        />
        <MetricItem
          label="Contestadas"
          value={summary.contested}
          tone={summary.contested > 0 ? 'warning' : 'neutral'}
          hint="A declaração contradiz a evidência"
        />
        <MetricItem label="Só no moderno" value={summary.modernOnly} hint="Sem par em pé no legado" />
      </MetricGrid>

      <ul className={shared.plainList} aria-label="O que este relatório não afirma">
        <li className={shared.lead}>
          &quot;Não implementado&quot; quer dizer que o casamento não achou correspondente no moderno. A funcionalidade
          pode existir lá com outra rota e outras chamadas: se existir, aponte o correspondente na lista.
        </li>
        {reach.validated ? null : (
          <li className={shared.lead}>
            Nenhum estado sai como validado: nenhum comportamento observado foi lido. O que está no destino aparece como
            não validado.
          </li>
        )}
        {reach.states.length > 0 ? (
          <li className={shared.lead}>
            Esta leitura não tem como dar os estados {reach.states.map((state) => PARITY_STATE[state].label).join(', ')}
            : o fato de que cada um depende não foi lido. Nessas linhas não há contagem.
          </li>
        ) : null}
        <li className={shared.lead}>
          Um par casado diz que o contrato coincide (a rota, as chamadas externas), não que as duas telas fazem a mesma
          coisa.
        </li>
      </ul>

      <div className={shared.tableWrap}>
        <table className={shared.table}>
          <caption className="visually-hidden">Contagem por estado de paridade</caption>
          <thead>
            <tr>
              <th scope="col">Estado</th>
              <th scope="col">Funcionalidades</th>
              <th scope="col">Validadas</th>
              <th scope="col">Não validadas</th>
              <th scope="col">O que quer dizer</th>
            </tr>
          </thead>
          <tbody>
            {summary.byState.map((count) => {
              const meta = PARITY_STATE[count.state];
              const unread = reach.states.includes(count.state);
              const qualified = STATES_WITH_VALIDATION.includes(count.state);
              return (
                <tr key={count.state}>
                  <th scope="row">
                    <StatusBadge tone={meta.tone} icon={SUPPORT_ICON[meta.tone]} variant="label">
                      {meta.label}
                    </StatusBadge>
                  </th>
                  <td data-label="Funcionalidades">{unread ? NO_DATA : count.total}</td>
                  <td data-label="Validadas">{qualified ? count.validated : NOT_APPLICABLE}</td>
                  <td data-label="Não validadas">{qualified ? count.notValidated : NOT_APPLICABLE}</td>
                  <td data-label="O que quer dizer">
                    {unread ? 'Não sai nesta leitura: o fato de que depende não foi lido.' : meta.hint}
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>

      <div className={styles.split}>
        <CountTable
          caption="Funcionalidades por classe de evidência"
          head="Evidência que sustenta o estado"
          rows={summary.byEvidence.map((count) => ({ name: sustainedByLabel(count.name), count: count.count }))}
        />
        <CountTable
          caption="Funcionalidades por menor classe de confiança"
          head="Menor classe entre as evidências"
          rows={summary.byConfidence.map((count) => ({ name: confidenceLabel(count.name), count: count.count }))}
        />
      </div>
    </section>
  );
}

function CountTable({
  caption,
  head,
  rows
}: {
  caption: string;
  head: string;
  rows: { name: string; count: number }[];
}) {
  return (
    <table className={`${shared.table} ${styles.narrow}`}>
      <caption className="visually-hidden">{caption}</caption>
      <thead>
        <tr>
          <th scope="col">{head}</th>
          <th scope="col">Funcionalidades</th>
        </tr>
      </thead>
      <tbody>
        {rows.map((row) => (
          <tr key={row.name}>
            <th scope="row">{row.name}</th>
            <td data-label="Funcionalidades">{row.count}</td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

/** As funcionalidades do moderno que nenhum par em pé aponta: novas, ou o correspondente que o casamento não achou. */
export function ModernOnly({ report }: { report: ParityReport }) {
  const total = report.summary?.modernOnly ?? report.modernOnly.length;
  if (total === 0) return null;

  return (
    <Disclosure summary={`Funcionalidades só no moderno (${total})`}>
      <div className={shared.group}>
        <p className={shared.lead}>
          Nenhum par em pé aponta para elas. Podem ser novas no moderno, ou o correspondente de uma funcionalidade do
          legado que o casamento não achou.
        </p>
        <div className={shared.tableWrap}>
          <table className={`${shared.table} ${styles.narrow}`}>
            <caption className="visually-hidden">Funcionalidades só no moderno</caption>
            <thead>
              <tr>
                <th scope="col">Funcionalidade</th>
                <th scope="col">Tipo</th>
              </tr>
            </thead>
            <tbody>
              {report.modernOnly.map((capability) => (
                <tr key={capability.id}>
                  <th scope="row" className={shared.mono}>
                    {capabilityName(capability)}
                  </th>
                  <td data-label="Tipo">{capabilityKindLabel(capability.kind)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        {report.cut.modernOnly > 0 ? (
          <p className={shared.lead}>
            Lista cortada em {report.cut.limit}: {report.cut.modernOnly} ficaram fora desta leitura.
          </p>
        ) : null}
      </div>
    </Disclosure>
  );
}
