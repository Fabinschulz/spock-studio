import { openExternalLink } from '@/shared/api';
import { Disclosure } from '@/shared/components/ui';
import { Button } from '@mariliz/ui-kit';
import { useId } from 'react';

import type { ResultSection } from '../../domain/delivery-result-types';
import { DeliveryResultIndicator } from './delivery-result-indicator';
import styles from './delivery-result.module.scss';

/** Uma leitura separada do resultado (progresso, cobertura, qualidade…): seus indicadores e, recolhido, o detalhe que cada um tem. */
export function DeliveryResultSection({ section }: { section: ResultSection }) {
  const titleId = useId();
  return (
    <section aria-labelledby={titleId} className={styles.section} data-section={section.id}>
      <h4 id={titleId} className={styles.sectionTitle}>
        {section.title}
      </h4>
      <p className={styles.question}>{section.question}</p>
      <ul className={styles.indicators} aria-label={`Leituras de ${section.title.toLowerCase()}`}>
        {section.indicators.map((item) => (
          <DeliveryResultIndicator key={item.id} indicator={item} />
        ))}
      </ul>
      {section.link ? (
        <div>
          <Button variant="outlined" size="small" onClick={() => void openExternalLink(section.link!)}>
            Abrir o PR no provedor
          </Button>
        </div>
      ) : null}
      {section.lists.length > 0 ? (
        <Disclosure summary={`Detalhes de ${section.title.toLowerCase()}`} className={styles.details}>
          {section.lists.map((list) => (
            <div key={list.id} className={styles.list}>
              <p className={styles.listTitle}>{list.title}</p>
              <ul className={styles.items}>
                {list.items.map((item, index) => (
                  // A mesma frase pode se repetir numa lista (dois arquivos iguais em passos diferentes); a lista é estática.
                  <li key={`${index}:${item}`}>{item}</li>
                ))}
              </ul>
            </div>
          ))}
        </Disclosure>
      ) : null}
    </section>
  );
}
