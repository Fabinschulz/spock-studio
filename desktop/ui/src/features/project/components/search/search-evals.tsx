import type { EngineClient } from '@/shared/api';
import { ConfirmGate, ErrorState, InlineNotice, MetricInsight, ResourceView, ScrollRegion } from '@/shared/components';
import { useAction, useAsyncResource } from '@/shared/hooks';
import type { SearchEvalDataset, SearchEvalRun, SearchEvalRunSummary, SearchEvalSummary } from '@/shared/schema';
import { formatEngineDate, plural } from '@/shared/utils';
import { Button, Disclosure } from '@mariliz/ui-kit';
import { useCallback, useEffect, useRef, useState, type RefObject } from 'react';

import {
  DATASET_EXAMPLE,
  DATASET_SCHEMA,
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
} from '../../domain/search-evals';
import {
  changeSince,
  hitRateReading,
  mrrReading,
  precisionReading,
  previousComparable,
  recallReading,
  runGlanceSummary
} from '../../domain/search-metric-reading';
import { evalSeries } from '../../domain/search-charts';
import pageStyles from '../../project-page.module.scss';
import {
  clearSearchEvals,
  measureSearchEvals,
  readSearchEvalRun,
  readSearchEvals,
  type SearchEvalsOverview
} from '../../service/search-evals-api';
import { EvalEvolutionChart } from './search-charts';
import styles from './search.module.scss';

/**
 * A qualidade da busca medida contra o gabarito que o time mantém no repositório do projeto. Sem gabarito não há número: o
 * bloco diz como criar o arquivo. Com gabarito, cada média aparece com o que entrou na conta e com quantas perguntas são.
 */
export function SearchEvalsSection({ client, projectId }: { client: EngineClient; projectId: string }) {
  const overview = useAsyncResource(
    useCallback(() => readSearchEvals(client, projectId), [client, projectId]),
    { keepPrevious: true }
  );

  return (
    <div className={styles.block}>
      <h3 className={styles.blockTitle}>Qualidade da busca</h3>
      <p className={styles.note}>
        A busca acha o que deveria? Só dá para responder com um gabarito: perguntas escritas pelo time, cada uma com os
        arquivos que precisam aparecer. O Spock roda cada pergunta pela busca do projeto e compara. Sem gabarito, este
        bloco não mostra número nenhum.
      </p>
      <ResourceView
        resource={overview}
        loading="Lendo o gabarito do projeto…"
        fallbackError="Não foi possível ler o gabarito do projeto."
      >
        {(value) => <EvalsBody client={client} projectId={projectId} overview={value} reload={overview.reload} />}
      </ResourceView>
    </div>
  );
}

interface EvalsBodyProps {
  client: EngineClient;
  projectId: string;
  overview: SearchEvalsOverview;
  reload: () => void;
}

function EvalsBody({ client, projectId, overview, reload }: EvalsBodyProps) {
  const { dataset, runs, retention, latest } = overview;
  // Uma medição antiga aberta pela tabela. Sem escolha, vale a mais recente.
  const [picked, setPicked] = useState<SearchEvalRun | null>(null);
  const resultTitle = useRef<HTMLHeadingElement>(null);
  const storedTitle = useRef<HTMLHeadingElement>(null);
  const measureButton = useRef<HTMLButtonElement>(null);
  const awaitingResult = useRef(false);
  const changed = useCallback(() => {
    setPicked(null);
    reload();
  }, [reload]);
  // O botão fica desligado enquanto a ação roda e solta o foco, que cairia no início da página. Depois de medir ele vai
  // para o título do resultado, quando o resultado chega; depois de apagar, para o título do que fica guardado.
  const afterMeasure = useCallback(() => {
    awaitingResult.current = true;
    changed();
  }, [changed]);
  const afterClear = useCallback(() => {
    changed();
    storedTitle.current?.focus();
  }, [changed]);
  const measuring = useAction(afterMeasure);
  const clearing = useAction(afterClear);
  const opening = useAction(
    useCallback(() => {
      resultTitle.current?.focus();
    }, [])
  );
  const busy = measuring.busy || clearing.busy || opening.busy;
  const run = picked ?? latest;
  const valid = dataset.state === 'valid';
  const latestId = latest?.id ?? null;

  useEffect(() => {
    if (!awaitingResult.current) return;
    awaitingResult.current = false;
    resultTitle.current?.focus();
  }, [latestId]);

  // A recusa do motor não traz resultado: o foco volta para o botão, que já está ligado de novo.
  useEffect(() => {
    if (!measuring.error) return;
    awaitingResult.current = false;
    measureButton.current?.focus();
  }, [measuring.error]);

  return (
    <>
      <DatasetStatus dataset={dataset} />
      <div className={styles.settingsActions}>
        <Button
          ref={measureButton}
          type="button"
          variant="contained"
          disabled={!valid || busy}
          onClick={() =>
            void measuring.run(() => measureSearchEvals(client, projectId), 'Não foi possível medir a busca.', {
              success: (measured) =>
                `Medição gravada: ${plural(measured.summary.questions, 'pergunta', 'perguntas')}. Os números estão abaixo.`
            })
          }
        >
          {measuring.busy ? 'Medindo…' : 'Medir agora'}
        </Button>
        <Button type="button" variant="outlined" size="small" disabled={busy} onClick={reload}>
          Ler o gabarito de novo
        </Button>
        <span className={styles.note}>
          {valid
            ? 'Cada pergunta vira uma busca no índice do projeto. Essas buscas não entram no histórico acima.'
            : 'A medição fica disponível quando o gabarito existir e passar na conferência.'}
        </span>
      </div>
      {measuring.notice ? <InlineNotice tone="success">{measuring.notice.text}</InlineNotice> : null}
      {measuring.error ? <ErrorState>{measuring.error}</ErrorState> : null}
      {opening.error ? <ErrorState>{opening.error}</ErrorState> : null}

      {run ? (
        <RunView run={run} runs={runs} dataset={dataset} latest={run.id === latest?.id} titleRef={resultTitle} />
      ) : (
        <p className={styles.note}>Este projeto ainda não foi medido neste computador.</p>
      )}

      {runs.length > 0 ? (
        <RunHistory
          runs={runs}
          retention={retention}
          dataset={dataset}
          shownId={run?.id ?? null}
          busy={busy}
          onOpen={(runId) =>
            void opening.run(async () => {
              setPicked(await readSearchEvalRun(client, projectId, runId));
            }, 'Não foi possível abrir a medição.')
          }
        />
      ) : null}

      <div className={styles.block}>
        <h4 ref={storedTitle} tabIndex={-1} className={styles.subTitle}>
          O que fica guardado da medição
        </h4>
        <p className={styles.note}>
          O gabarito é um arquivo do projeto: o Spock só o lê, e ele fica fora do índice. Cada medição fica num arquivo
          na pasta de dados do Spock Studio, neste computador, com as médias, a posição de cada arquivo esperado e os
          documentos que a busca entregou. O texto das perguntas e o corpo dos trechos não são guardados. Ficam as{' '}
          {retention} medições mais recentes do projeto.
        </p>
        <ConfirmGate
          label="Apagar medições"
          confirmLabel="Apagar medições"
          busy={busy}
          message={`${plural(runs.length, 'medição guardada sai', 'medições guardadas saem')} deste computador e não há como desfazer. O gabarito, que é do projeto, fica como está.`}
          onConfirm={() =>
            void clearing.run(() => clearSearchEvals(client, projectId), 'Não foi possível apagar as medições.', {
              success: (removed) => `${plural(removed, 'medição apagada', 'medições apagadas')}.`
            })
          }
        >
          {(ask) => (
            <div className={styles.settingsActions}>
              <Button type="button" variant="outlined" color="error" disabled={busy || runs.length === 0} onClick={ask}>
                {clearing.busy ? 'Apagando…' : 'Apagar medições'}
              </Button>
              {runs.length === 0 ? <span className={styles.note}>Não há medições guardadas para apagar.</span> : null}
            </div>
          )}
        </ConfirmGate>
        {clearing.notice ? <InlineNotice tone="success">{clearing.notice.text}</InlineNotice> : null}
        {clearing.error ? <ErrorState>{clearing.error}</ErrorState> : null}
      </div>
    </>
  );
}

function DatasetStatus({ dataset }: { dataset: SearchEvalDataset }) {
  if (dataset.state === 'missing') {
    return (
      <InlineNotice tone="info" title="Sem gabarito para este projeto">
        <p>
          Recall, Hit Rate, MRR, Precision e NDCG só existem com gabarito. Para medir, crie o arquivo{' '}
          <code className={styles.mono}>{dataset.path}</code> no repositório do projeto, no formato{' '}
          <code className={styles.mono}>{DATASET_SCHEMA}</code>, e mantenha-o no git com o resto do código. O Spock só
          lê esse arquivo: não cria, não corrige e não completa.
        </p>
        <Disclosure summary="Exemplo do arquivo e regras">
          <div className={styles.topicBody}>
            <pre className={styles.formula}>{DATASET_EXAMPLE}</pre>
            <ul>
              <li>Os caminhos do exemplo são inventados: use arquivos que existem no seu projeto.</li>
              <li>
                <code className={styles.mono}>expect</code> lista os arquivos que precisam aparecer na busca;{' '}
                <code className={styles.mono}>reject</code>, que é opcional, os que não podem aparecer entre os
                primeiros.
              </li>
              <li>
                <code className={styles.mono}>type</code> é um de: {dataset.types.join(', ')}.
              </li>
              <li>
                Até {dataset.limits.questions} perguntas, cada uma com até {dataset.limits.questionLength} caracteres,
                que é o teto da busca.
              </li>
              <li>Cada arquivo citado precisa existir e ser lido pelo índice pelas regras de conhecimento de agora.</li>
            </ul>
          </div>
        </Disclosure>
      </InlineNotice>
    );
  }
  if (dataset.state !== 'valid') {
    const hidden = dataset.problemsTotal - dataset.problems.length;
    return (
      <InlineNotice
        tone="warning"
        title={`O gabarito tem ${plural(dataset.problemsTotal, 'problema', 'problemas')} e não pode ser medido`}
      >
        <p>
          Arquivo <code className={styles.mono}>{dataset.path}</code>. Corrija no projeto e leia o gabarito de novo. O
          Spock não altera o arquivo.
        </p>
        <ul aria-label="Problemas do gabarito">
          {dataset.problems.map((problem) => (
            <li key={problem}>{problem}</li>
          ))}
        </ul>
        {hidden > 0 ? (
          <p>
            Mostrando {dataset.problems.length} de {dataset.problemsTotal}: os outros aparecem depois que estes forem
            corrigidos.
          </p>
        ) : null}
      </InlineNotice>
    );
  }
  return (
    <dl className={styles.facts} aria-label="Gabarito do projeto">
      <dt>Gabarito</dt>
      <dd className={styles.mono}>{dataset.path}</dd>
      <dt>Perguntas</dt>
      <dd>{dataset.questions}</dd>
      <dt>Impressão do arquivo</dt>
      <dd className={styles.mono}>{dataset.hash ? shortHash(dataset.hash) : 'Sem impressão'}</dd>
    </dl>
  );
}

interface RunViewProps {
  run: SearchEvalRun;
  runs: readonly SearchEvalRunSummary[];
  dataset: SearchEvalDataset;
  latest: boolean;
  titleRef: RefObject<HTMLHeadingElement | null>;
}

function RunView({ run, runs, dataset, latest, titleRef }: RunViewProps) {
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

interface RunHistoryProps {
  runs: SearchEvalRunSummary[];
  retention: number;
  dataset: SearchEvalDataset;
  shownId: string | null;
  busy: boolean;
  onOpen: (runId: string) => void;
}

function RunHistory({ runs, retention, dataset, shownId, busy, onOpen }: RunHistoryProps) {
  return (
    <div className={styles.block}>
      <h4 className={styles.subTitle}>Medições guardadas</h4>
      <ScrollRegion className={styles.tableScroll} label="Medições guardadas">
        <table className={styles.table}>
          <caption>
            Só se comparam medições com a mesma impressão do gabarito. Ficam as {retention} mais recentes do projeto.
          </caption>
          <thead>
            <tr>
              <th scope="col">Quando</th>
              <th scope="col">Gabarito</th>
              <th scope="col">Índice</th>
              <th scope="col" className={styles.numeric}>
                Perguntas
              </th>
              <th scope="col" className={styles.numeric}>
                Recall
              </th>
              <th scope="col" className={styles.numeric}>
                Hit Rate
              </th>
              <th scope="col" className={styles.numeric}>
                MRR
              </th>
              <th scope="col">Abrir</th>
            </tr>
          </thead>
          <tbody>
            {runs.map((run) => {
              const at = headlineAt(run.summary);
              const when = formatEngineDate(run.measuredAt);
              return (
                <tr key={run.id}>
                  <th scope="row" className={styles.nowrap}>
                    {when}
                  </th>
                  <td>
                    <span className={styles.mono}>{shortHash(run.datasetHash)}</span>
                    {sameDataset(run, dataset) ? ' (o de agora)' : ''}
                  </td>
                  <td className={styles.mono}>{run.indexGeneration ?? 'Sem geração'}</td>
                  <td className={styles.numeric}>{run.summary.questions}</td>
                  <td className={styles.numeric}>{at ? `${formatUnit(at.recall)} (@${at.k})` : 'Sem medida'}</td>
                  <td className={styles.numeric}>{at ? `${formatUnit(at.hitRate)} (@${at.k})` : 'Sem medida'}</td>
                  <td className={styles.numeric}>{formatUnit(run.summary.mrr)}</td>
                  <td>
                    {run.id === shownId ? (
                      <span className={styles.muted}>Aberta acima</span>
                    ) : (
                      <Button
                        type="button"
                        variant="text"
                        size="small"
                        disabled={busy}
                        aria-label={`Abrir a medição de ${when}`}
                        onClick={() => onOpen(run.id)}
                      >
                        Abrir
                      </Button>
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
