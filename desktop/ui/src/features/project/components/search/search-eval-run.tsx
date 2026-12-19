import { InlineNotice, MetricInsight, ScrollRegion } from '@/shared/components';
import type { SearchEvalDataset, SearchEvalRun, SearchEvalRunSummary, SearchEvalSummary } from '@/shared/schema';
import { formatEngineDate, plural } from '@/shared/utils';
import { Disclosure } from '@mariliz/ui-kit';
import { type RefObject } from 'react';

import {
  evalTypeLabel,
  formatUnit,
  headlineAt,
  hitRateHint,
  mrrHint,
  positionLabel,
  precisionHint,
  questionRows,
  recallHint,
  runScope,
  sameDataset,
  shortHash,
  weightNote
} from '../../domain/search/search-evals';
import {
  changeSince,
  hitRateReading,
  mrrReading,
  precisionReading,
  previousComparable,
  recallReading,
  runGlanceSummary
} from '../../domain/search/search-metric-reading';
import { evalSeries } from '../../domain/search/search-charts';
import pageStyles from '../../project-page.module.scss';
import { EvalEvolutionChart } from './search-charts';
import styles from './search.module.scss';

interface RunViewProps {
  run: SearchEvalRun;
  runs: readonly SearchEvalRunSummary[];
  dataset: SearchEvalDataset;
  latest: boolean;
  titleRef: RefObject<HTMLHeadingElement | null>;
}

export function RunView({ run, runs, dataset, latest, titleRef }: RunViewProps) {
  const { summary } = run;
  const headline = headlineAt(summary);
  const same = sameDataset(run, dataset);
  const rows = questionRows(run, dataset);
  const previous = same ? previousComparable(run, runs) : null;
  const series = evalSeries(run, runs);
  // Sem medição anterior do mesmo gabarito, ou sem o mesmo K nela, não há o que comparar.
  const changeFrom = (current: number, pick: (earlier: SearchEvalSummary) => number | undefined) => {
    const earlier = previous ? pick(previous.summary) : undefined;
    return earlier === undefined ? undefined : changeSince(current, earlier, summary.questions);
  };

  return (
    <div className={styles.block}>
      <h4 ref={titleRef} tabIndex={-1} className={styles.blockTitle}>
        {latest ? 'Medição mais recente' : 'Medição anterior'}: {formatEngineDate(run.measuredAt)}
      </h4>
      <dl className={styles.facts}>
        <dt>O que foi medido</dt>
        <dd>{runScope(run)}</dd>
        <dt>Gabarito usado</dt>
        <dd>
          <span className={styles.mono}>{run.datasetPath}</span>, impressão{' '}
          <span className={styles.mono}>{shortHash(run.datasetHash)}</span>
        </dd>
        <dt>Geração do índice</dt>
        <dd className={styles.mono}>{run.indexGeneration ?? 'O motor não informou'}</dd>
      </dl>
      {same ? null : (
        <InlineNotice tone="warning" title="O gabarito de agora não é o desta medição">
          {dataset.hash
            ? `O arquivo mudou depois (impressão atual ${shortHash(dataset.hash)}). Os números abaixo são do gabarito antigo e não se comparam com uma medição nova; o texto das perguntas não é mostrado porque a medição não o guarda.`
            : 'O arquivo não está mais no projeto. Os números abaixo são do gabarito que existia; o texto das perguntas não é mostrado porque a medição não o guarda.'}
        </InlineNotice>
      )}

      {headline ? (
        <>
          <p className={styles.glance} role="status">
            {runGlanceSummary(run, headline.k)}
          </p>
          <ul className={pageStyles.insights} aria-label="Qualidade da busca nesta medição">
            <MetricInsight
              label={`Recall@${headline.k}`}
              value={formatUnit(headline.recall)}
              ratio={headline.recall}
              calculation={recallHint(headline, summary)}
              change={changeFrom(
                headline.recall,
                (earlier) => earlier.at.find((item) => item.k === headline.k)?.recall
              )}
              {...recallReading(run, headline.k)}
            />
            <MetricInsight
              label={`Precision@${headline.k}`}
              value={formatUnit(headline.precision)}
              ratio={headline.precision}
              calculation={precisionHint(headline, summary)}
              change={changeFrom(
                headline.precision,
                (earlier) => earlier.at.find((item) => item.k === headline.k)?.precision
              )}
              {...precisionReading(run, headline.k)}
            />
            <MetricInsight
              label={`Hit Rate@${headline.k}`}
              value={formatUnit(headline.hitRate)}
              ratio={headline.hitRate}
              calculation={hitRateHint(headline, summary)}
              change={changeFrom(
                headline.hitRate,
                (earlier) => earlier.at.find((item) => item.k === headline.k)?.hitRate
              )}
              {...hitRateReading(run, headline.k)}
            />
            <MetricInsight
              label="MRR"
              value={formatUnit(summary.mrr)}
              ratio={summary.mrr}
              calculation={mrrHint(summary)}
              change={changeFrom(summary.mrr, (earlier) => earlier.mrr)}
              {...mrrReading(run)}
            />
          </ul>
        </>
      ) : null}
      <p className={styles.note}>
        {weightNote(summary)} As médias vão de 0 a 1 e não são percentuais de cobertura do projeto. Para saber se a
        busca melhorou, compare com a medição anterior do mesmo gabarito{previous ? '' : ' (ainda não existe)'}: cada
        cartão diz se subiu, caiu ou ficou estável. Em "Como ler", cada métrica explica o que é, para que serve e o que
        não prova.
      </p>

      {series ? (
        <div className={styles.block}>
          <h5 className={styles.subTitle}>Evolução entre medições</h5>
          <EvalEvolutionChart series={series} />
        </div>
      ) : null}

      <div className={styles.pair}>
        <div className={styles.block}>
          <h5 className={styles.subTitle}>Recall e Hit Rate por posição de corte</h5>
          <ScrollRegion className={styles.tableScroll} label="Recall e Hit Rate por posição de corte">
            <table className={styles.table}>
              <caption>
                K é quantas posições da lista contam. A lista são os documentos distintos entregues, na ordem.
              </caption>
              <thead>
                <tr>
                  <th scope="col">K</th>
                  <th scope="col" className={styles.numeric}>
                    Recall@K
                  </th>
                  <th scope="col" className={styles.numeric}>
                    Esperados achados
                  </th>
                  <th scope="col" className={styles.numeric}>
                    Hit Rate@K
                  </th>
                  <th scope="col" className={styles.numeric}>
                    Perguntas com acerto
                  </th>
                </tr>
              </thead>
              <tbody>
                {summary.at.map((at) => (
                  <tr key={at.k}>
                    <th scope="row">{at.k}</th>
                    <td className={styles.numeric}>{formatUnit(at.recall)}</td>
                    <td className={styles.numeric}>
                      {at.expectedFound} de {summary.expected}
                    </td>
                    <td className={styles.numeric}>{formatUnit(at.hitRate)}</td>
                    <td className={styles.numeric}>
                      {at.hits} de {summary.questions}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </ScrollRegion>
        </div>

        <div className={styles.block}>
          <h5 className={styles.subTitle}>Precision e NDCG (piso)</h5>
          <ScrollRegion className={styles.tableScroll} label="Precision e NDCG por posição de corte">
            <table className={styles.table}>
              <caption>
                São piso: o gabarito lista o que precisa aparecer, não tudo o que serve. Um arquivo certo que ninguém
                listou conta como errado. O NDCG é a versão binária (relevante ou não).
              </caption>
              <thead>
                <tr>
                  <th scope="col">K</th>
                  <th scope="col" className={styles.numeric}>
                    Precision@K
                  </th>
                  <th scope="col" className={styles.numeric}>
                    NDCG@K
                  </th>
                </tr>
              </thead>
              <tbody>
                {summary.at.map((at) => (
                  <tr key={at.k}>
                    <th scope="row">{at.k}</th>
                    <td className={styles.numeric}>{formatUnit(at.precision)}</td>
                    <td className={styles.numeric}>{formatUnit(at.ndcg)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </ScrollRegion>
        </div>
      </div>

      <dl className={styles.facts}>
        <dt>Sem documento entregue</dt>
        <dd>
          {summary.empty} de {plural(summary.questions, 'pergunta', 'perguntas')}
        </dd>
        <dt>Com vazamento</dt>
        <dd>
          {summary.leaks} de {plural(summary.questions, 'pergunta', 'perguntas')} (arquivo recusado nas {run.leakDepth}{' '}
          primeiras posições)
        </dd>
      </dl>

      <h5 className={styles.subTitle}>Por pergunta</h5>
      <ScrollRegion className={styles.tableScroll} label="Medição por pergunta">
        <table className={styles.table}>
          <caption>
            A posição é a do arquivo na lista de documentos distintos entregues. Documento do motor (decisão, commit,
            referência) também ocupa posição.
          </caption>
          <thead>
            <tr>
              <th scope="col">Pergunta</th>
              <th scope="col">Arquivos esperados</th>
              {headline ? (
                <th scope="col" className={styles.numeric}>
                  Recall@{headline.k}
                </th>
              ) : null}
              <th scope="col">Lista entregue</th>
              <th scope="col">Vazamento</th>
            </tr>
          </thead>
          <tbody>
            {rows.map(({ question, text, rejects }) => {
              const at = headline ? question.at.find((item) => item.k === headline.k) : undefined;
              return (
                <tr key={question.id}>
                  <th scope="row" className={styles.query}>
                    {text ? <span>{text}</span> : null}
                    <span className={`${styles.mono} ${styles.muted}`}>
                      {text ? ' ' : ''}
                      {question.id}
                    </span>
                    <span className={styles.muted}> · {evalTypeLabel(question.type)}</span>
                  </th>
                  <td>
                    <ul className={`${styles.plainList} ${styles.paths}`}>
                      {question.expect.map((item) => (
                        <li key={item.path}>
                          <span className={styles.mono}>{item.path}</span>: {positionLabel(item.position)}
                        </li>
                      ))}
                    </ul>
                  </td>
                  {headline ? <td className={styles.numeric}>{at ? formatUnit(at.recall) : 'Sem medida'}</td> : null}
                  <td>
                    {question.documents.length === 0 ? (
                      <span>Nenhum documento</span>
                    ) : (
                      <Disclosure
                        summary={`${plural(question.documents.length, 'documento', 'documentos')} de ${question.id}`}
                      >
                        <ol className={styles.paths}>
                          {question.documents.map((path) => (
                            <li key={path} className={styles.mono}>
                              {path}
                            </li>
                          ))}
                        </ol>
                      </Disclosure>
                    )}
                    {question.withheld > 0 ? (
                      <span className={styles.muted}>
                        {' '}
                        {plural(question.withheld, 'trecho retido', 'trechos retidos')} fora da lista.
                      </span>
                    ) : null}
                  </td>
                  <td>
                    {question.leaks.length > 0 ? (
                      <span className={styles.mono}>{question.leaks.join(', ')}</span>
                    ) : rejects && rejects.length === 0 ? (
                      'Sem arquivo recusado'
                    ) : (
                      'Nenhum'
                    )}
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </ScrollRegion>
    </div>
  );
}
