import { CollapsibleSection, StatusChip } from '@/shared/components';
import { Disclosure } from '@mariliz/ui-kit';
import { Fragment, useId } from 'react';

import { availabilityInfo, METRIC_TOPICS, SEARCH_GLOSSARY, type MetricTopic } from '../../domain/search-glossary';
import styles from './search.module.scss';

/**
 * "Entenda as métricas": o que cada número da área Busca quer dizer, com a fórmula e o que o Spock faz de fato. O resumo de
 * cada conceito fica à vista; a fórmula, o exemplo e o detalhe técnico abrem a pedido.
 */
export function SearchMetricsGuide() {
  const glossaryId = useId();

  return (
    <CollapsibleSection title="Entenda as métricas" hint="O que cada número quer dizer">
      <p className={styles.note}>
        O que cada número desta área quer dizer e como o Spock o usa. As métricas de qualidade (Recall, Precision, MRR,
        NDCG e Hit Rate) pedem um gabarito de relevância: elas só aparecem no bloco Qualidade da busca, quando o projeto
        tem o gabarito. Sem ele o número não existe, e esta área não mostra nenhum no lugar. Os exemplos numéricos
        abaixo são didáticos e não saem do seu projeto.
      </p>
      <ul className={styles.plainList} aria-label="Conceitos da busca">
        {METRIC_TOPICS.map((topic) => (
          <Topic key={topic.id} topic={topic} />
        ))}
      </ul>

      <h4 id={glossaryId} className={styles.blockTitle}>
        Glossário técnico
      </h4>
      <dl className={styles.glossary} aria-labelledby={glossaryId}>
        {SEARCH_GLOSSARY.map((entry) => (
          <div key={entry.term}>
            <dt>{entry.term}</dt>
            <dd>
              {entry.short}
              {entry.detail ? (
                <Disclosure summary={`Detalhe técnico de ${entry.term}`}>
                  <p className={styles.note}>{entry.detail}</p>
                </Disclosure>
              ) : null}
            </dd>
          </div>
        ))}
      </dl>
    </CollapsibleSection>
  );
}

function Topic({ topic }: { topic: MetricTopic }) {
  const availability = availabilityInfo(topic.availability);

  return (
    <li className={styles.topic}>
      <div className={styles.topicHead}>
        <h4 className={styles.topicTitle}>{topic.title}</h4>
        {availability ? <StatusChip tone={availability.tone}>{availability.label}</StatusChip> : null}
      </div>
      <p>{topic.summary}</p>
      <Disclosure summary={`${topic.title}: ${topic.formulas ? 'fórmula e detalhes' : 'detalhes'}`}>
        <div className={styles.topicBody}>
          <ul>
            {topic.points.map((point) => (
              <li key={point}>{point}</li>
            ))}
          </ul>
          {topic.formulas?.map((formula) => (
            <div key={formula.text} className={styles.block}>
              <p className={styles.formula}>{formula.text}</p>
              {formula.legend ? (
                <dl className={styles.facts}>
                  {formula.legend.map((item) => (
                    <Fragment key={item.symbol}>
                      <dt className={styles.mono}>{item.symbol}</dt>
                      <dd>{item.meaning}</dd>
                    </Fragment>
                  ))}
                </dl>
              ) : null}
            </div>
          ))}
          {topic.example ? (
            <p>
              <strong>Exemplo didático, com números inventados:</strong> {topic.example}
            </p>
          ) : null}
          <p>
            <strong>No Spock:</strong> {topic.spock}
          </p>
        </div>
      </Disclosure>
    </li>
  );
}
