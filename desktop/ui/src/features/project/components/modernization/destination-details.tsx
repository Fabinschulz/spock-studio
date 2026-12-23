import { StatusBadge } from '@/shared/components';
import type { DecisionDestination } from '@/shared/schema';

import { NO_DATA, channelLabel, dayLabel, policyNote, versionSupport } from '../../domain/destination';
import { SUPPORT_ICON } from './modernization-labels';
import styles from './modernization.module.scss';

/**
 * Os campos estruturados da decisão do destino, como foram gravados. O suporte é o que o catálogo dizia no dia do
 * registro: a tela não o recalcula, e o que o catálogo não sabia sai como "Sem dado".
 */
export function DestinationDetails({ destination }: { destination: DecisionDestination }) {
  const { constraints, discarded, project } = destination;

  return (
    <div className={styles.group}>
      <div className={styles.tableWrap}>
        <table className={styles.table}>
          <caption className="visually-hidden">Versões candidatas do destino</caption>
          <thead>
            <tr>
              <th scope="col">Tecnologia</th>
              <th scope="col">Linha candidata</th>
              <th scope="col">Canal</th>
              <th scope="col">Suporte</th>
              <th scope="col">Fim do suporte</th>
              <th scope="col">Recomendada na data</th>
            </tr>
          </thead>
          <tbody>
            {destination.versions.map((version) => {
              const support = versionSupport(version);
              return (
                <tr key={`${version.name}-${version.cycle}`}>
                  <th scope="row">{version.name}</th>
                  <td className={styles.mono}>{version.cycle}</td>
                  <td>{channelLabel(version.channel)}</td>
                  <td>
                    <StatusBadge tone={support.tone} icon={SUPPORT_ICON[support.tone]} variant="label">
                      {support.label}
                    </StatusBadge>
                  </td>
                  <td>{dayLabel(version.eol)}</td>
                  <td>{policyNote(version)}</td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>

      <dl className={styles.facts}>
        <div>
          <dt>Banco</dt>
          <dd>{constraints.database ?? NO_DATA}</dd>
        </div>
        <div>
          <dt>Hospedagem</dt>
          <dd>{constraints.hosting ?? NO_DATA}</dd>
        </div>
        <div>
          <dt>Pipeline</dt>
          <dd>{constraints.pipeline ?? NO_DATA}</dd>
        </div>
        <div>
          <dt>Projeto de destino</dt>
          <dd>{project ? `${project.name} (${project.projectId})` : NO_DATA}</dd>
        </div>
        <div>
          <dt>Alternativas descartadas</dt>
          <dd>
            {discarded.length === 0 ? (
              NO_DATA
            ) : (
              <ul className={styles.plainList}>
                {discarded.map((item) => (
                  <li key={item.option}>
                    {item.option}: {item.reason}
                  </li>
                ))}
              </ul>
            )}
          </dd>
        </div>
        <div>
          <dt>Catálogo de versões</dt>
          <dd>Lido em {dayLabel(destination.catalogGeneratedAt)}, sem consulta à rede.</dd>
        </div>
      </dl>
    </div>
  );
}
