import { Disclosure } from '@/shared/components';
import type { ParityReport } from '@/shared/schema';

import shared from '../modernization/modernization.module.scss';
import { screenWording, sideLabel } from '../../domain/parity';

/**
 * O que esta leitura não viu e o que ela cortou. Os pontos cegos são as frases do motor, uma por limite de leitura: a tela
 * não os resume nem escolhe quais mostrar.
 */
export function ParityLimits({ report }: { report: ParityReport }) {
  const { blindSpots, cut } = report;
  const omitted = cut.items + cut.modernOnly;

  return (
    <section className={shared.group} aria-label="Pontos cegos e cortes">
      <div className={shared.groupHead}>
        <h3 className={shared.groupTitle}>Pontos cegos e cortes</h3>
        <span className={shared.groupHint}>O que esta leitura não viu e o que ficou fora dela</span>
      </div>

      <p className={shared.lead}>
        {omitted > 0
          ? `Cada lista mostra até ${cut.limit} itens: ${cut.items} funcionalidades do legado e ${cut.modernOnly} só do moderno ficaram fora desta leitura.`
          : `Nenhuma lista foi cortada nesta leitura (o teto é de ${cut.limit} itens por lista).`}
      </p>

      {blindSpots.length === 0 ? (
        <p className={shared.lead}>O motor não declarou pontos cegos nesta leitura.</p>
      ) : (
        <Disclosure summary={`Pontos cegos desta leitura (${blindSpots.length})`} defaultOpen>
          <ul className={shared.plainList} aria-label="Pontos cegos desta leitura">
            {blindSpots.map((spot, index) => (
              <li key={`${spot.kind}-${spot.where ?? index}`} className={shared.lead}>
                {spot.where ? `No ${sideLabel(spot.where)}: ` : ''}
                {screenWording(spot.detail)}
              </li>
            ))}
          </ul>
        </Disclosure>
      )}
    </section>
  );
}
