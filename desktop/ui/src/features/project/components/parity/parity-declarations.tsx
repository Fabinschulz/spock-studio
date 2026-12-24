import type { ParityDeclaration, ParityReport } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';

import shared from '../modernization/modernization.module.scss';
import { NO_DATA, VERDICT, authorLabel, declarationRows } from '../../domain/parity';
import styles from './parity.module.scss';

/**
 * Todas as declarações guardadas do par, da mais nova para a mais antiga, com o que cada uma fez nesta leitura. A órfã
 * (a funcionalidade declarada sumiu do índice) continua guardada e volta a valer se a funcionalidade reaparecer.
 */
export function ParityDeclarations({
  declarations,
  report
}: {
  declarations: ParityDeclaration[];
  report: ParityReport;
}) {
  const rows = declarationRows(declarations, report);
  const counts = report.summary?.declarations ?? null;

  return (
    <section className={shared.group} aria-label="Declarações">
      <div className={shared.groupHead}>
        <h3 className={shared.groupTitle}>Declarações</h3>
        <span className={shared.groupHint}>O que você já decidiu neste par; nenhuma é editada nem apagada</span>
      </div>

      {rows.length === 0 ? (
        <p className={shared.lead}>Nenhuma declaração gravada para este par.</p>
      ) : (
        <>
          {counts ? (
            <p className={shared.lead}>
              Em vigor nesta leitura: {counts.received}. Aplicadas: {counts.applied}. Sem efeito: {counts.idle}.
              Vencidas por outra mais nova: {counts.overridden}. Órfãs: {counts.orphaned}.
            </p>
          ) : null}
          <div className={shared.tableWrap}>
            <table className={shared.table}>
              <caption className="visually-hidden">Declarações de paridade do par</caption>
              <thead>
                <tr>
                  <th scope="col">Declaração</th>
                  <th scope="col">No legado</th>
                  <th scope="col">No moderno</th>
                  <th scope="col">Motivo</th>
                  <th scope="col">Quem e quando</th>
                  <th scope="col">Situação</th>
                </tr>
              </thead>
              <tbody>
                {rows.map(({ declaration, legacy, modern, standing, orphaned }) => (
                  <tr key={declaration.id}>
                    <th scope="row">
                      {VERDICT[declaration.verdict].done}
                      <span className={`${shared.versionId} ${styles.block}`}>{declaration.id}</span>
                    </th>
                    <td data-label="No legado" className={shared.mono}>
                      {legacy}
                    </td>
                    <td data-label="No moderno" className={modern ? shared.mono : undefined}>
                      {modern ?? 'Não se aplica'}
                    </td>
                    <td data-label="Motivo">{declaration.reason ?? NO_DATA}</td>
                    <td data-label="Quem e quando">
                      {authorLabel(declaration.author)},{' '}
                      <time dateTime={declaration.declaredAt}>{formatEngineDate(declaration.declaredAt)}</time>
                    </td>
                    <td data-label="Situação" className={orphaned ? styles.orphaned : undefined}>
                      {standing}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </>
      )}
    </section>
  );
}
