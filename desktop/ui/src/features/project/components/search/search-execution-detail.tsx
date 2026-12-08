import type { EngineClient } from '@/shared/api';
import { InlineNotice, ResourceView, StatusChip, Term } from '@/shared/components';
import { useAsyncResource } from '@/shared/hooks';
import type { SearchExecution, SearchTrace, SearchTracePass, SearchTraceResult } from '@/shared/schema';
import { formatEngineDate, plural } from '@/shared/utils';
import { Button, Disclosure } from '@mariliz/ui-kit';
import { useCallback, useEffect, useId, useRef, type ReactNode } from 'react';

import {
  channelLabel,
  deliveryState,
  formatBm25,
  formatFactor,
  formatMs,
  formatScore,
  fusionLabel,
  kindLabel,
  lapLabel,
  originLabel,
  outcomeInfo,
  resultChannels,
  roundFunnel,
  roundLabel,
  scoreReading,
  tierLabel
} from '../../domain/search-executions';
import { readSearchExecution } from '../../service/search-executions-api';
import { ChannelCounts, CompositionChart, FunnelChart, ScoreCurveChart } from './search-charts';
import styles from './search.module.scss';

interface SearchExecutionDetailProps {
  client: EngineClient;
  projectId: string;
  executionId: string;
  onClose: () => void;
}

/**
 * Uma busca inteira: o que foi pedido, como o índice resolveu e o que chegou. Tudo aqui sai do registro que o motor gravou
 * na hora da busca; nada é recalculado na tela.
 */
export function SearchExecutionDetail({ client, projectId, executionId, onClose }: SearchExecutionDetailProps) {
  const execution = useAsyncResource(
    useCallback(() => readSearchExecution(client, projectId, executionId), [client, projectId, executionId])
  );
  const titleId = useId();
  const title = useRef<HTMLHeadingElement>(null);

  // Quem abriu a inspeção pelo teclado ou com leitor de tela cai no começo dela, e não no fim da tabela.
  useEffect(() => {
    title.current?.focus();
  }, [executionId]);

  return (
    <section className={styles.detail} aria-labelledby={titleId}>
      <div className={styles.detailHead}>
        <h3 id={titleId} ref={title} tabIndex={-1} className={styles.detailTitle}>
          Inspeção da busca
        </h3>
        <Button type="button" variant="outlined" size="small" onClick={onClose}>
          Fechar inspeção
        </Button>
      </div>
      <ResourceView resource={execution} loading="Lendo a busca…" fallbackError="Não foi possível ler esta busca.">
        {(value) => <ExecutionBody execution={value} />}
      </ResourceView>
    </section>
  );
}

function ExecutionBody({ execution }: { execution: SearchExecution }) {
  const outcome = outcomeInfo(execution.outcome);
  const trace = execution.trace;

  return (
    <>
      <div className={styles.block}>
        <h4 className={styles.subTitle}>O pedido</h4>
        <dl className={styles.facts}>
          <Fact label="Consulta">
            {execution.query === null ? (
              <span className={styles.muted}>
                Texto não guardado: a guarda estava desligada neste projeto na hora da busca.
              </span>
            ) : (
              execution.query
            )}
            {execution.queryRedacted ? (
              <>
                {' '}
                <StatusChip tone="warning">Segredo omitido</StatusChip>
              </>
            ) : null}
          </Fact>
          <Fact label="Tamanho da consulta">
            {plural(execution.queryLength, 'caractere', 'caracteres')}
            {execution.termCount === null
              ? ''
              : `, ${plural(execution.termCount, 'termo', 'termos')} depois de normalizar`}
          </Fact>
          <Fact label="Origem">
            {originLabel(execution.origin)}
            {execution.client ? ` · ${execution.client}` : ''}
          </Fact>
          <Fact label="Quando">{formatEngineDate(execution.executedAt)}</Fact>
          <Fact label="Limite pedido">{plural(execution.limit, 'trecho', 'trechos')}</Fact>
          <Fact label="Filtro de stack">{execution.stacks.length > 0 ? execution.stacks.join(', ') : 'Nenhum'}</Fact>
          <Fact label="Geração do índice">
            {execution.indexGeneration ? (
              <span className={styles.mono}>{execution.indexGeneration}</span>
            ) : (
              'Não informada'
            )}
          </Fact>
          <Fact label="Identificador">
            <span className={styles.mono}>{execution.id}</span>
          </Fact>
          <Fact label="Impressão da consulta">
            <span className={styles.mono}>{execution.queryHash}</span>
          </Fact>
        </dl>
        {execution.queryRedacted ? (
          <p className={styles.note}>
            Um trecho com cara de segredo foi trocado por uma marca antes de a consulta ser gravada. A busca rodou com o
            texto original.
          </p>
        ) : null}
        <p className={styles.note}>
          A impressão é um resumo do texto da consulta: duas buscas com a mesma impressão tiveram o mesmo texto.
        </p>
      </div>

      <div className={styles.block}>
        <h4 className={styles.subTitle}>Desfecho</h4>
        <p>
          <StatusChip tone={outcome.tone}>{outcome.label}</StatusChip> {outcome.meaning}
        </p>
        {execution.error ? (
          <InlineNotice tone="danger" title="Erro registrado">
            {execution.error}
          </InlineNotice>
        ) : null}
        <dl className={styles.facts}>
          <Fact label="Trechos que o índice devolveu">{execution.retrieved}</Fact>
          <Fact label="Retidos na conferência">{execution.withheld}</Fact>
          <Fact label="Entregues a quem pediu">{execution.delivered}</Fact>
        </dl>
      </div>

      <Timings execution={execution} />

      {trace ? <Resolution trace={trace} /> : <NoTrace outcome={execution.outcome} />}

      <Results execution={execution} />
    </>
  );
}

function Timings({ execution }: { execution: SearchExecution }) {
  const trace = execution.trace;
  return (
    <div className={styles.block}>
      <h4 className={styles.subTitle}>Tempos</h4>
      <dl className={styles.facts}>
        <Fact label="Total no motor">{formatMs(execution.durationMs)}</Fact>
        {execution.stages ? (
          <>
            <Fact label="Ida e volta ao índice">{formatMs(execution.stages.runtimeMs)}</Fact>
            <Fact label="Conferência dos trechos">{formatMs(execution.stages.verificationMs)}</Fact>
          </>
        ) : null}
        {trace ? <Fact label="Busca dentro do índice">{formatMs(trace.timingsMs.total)}</Fact> : null}
      </dl>
      <p className={styles.note}>
        A ida e volta inclui a comunicação com o processo do índice, por isso é maior que a busca dentro dele. A
        conferência compara cada trecho com as regras de conhecimento de agora e com o que mudou no disco.
      </p>
    </div>
  );
}

function NoTrace({ outcome }: { outcome: string }) {
  const reason =
    outcome === 'notIndexed'
      ? 'O projeto não tinha índice, então nenhuma busca rodou.'
      : outcome === 'failed'
        ? 'A busca falhou antes de o índice devolver como resolveu.'
        : 'O índice não devolveu o rastro desta busca, ou ele foi gravado num formato que esta versão não lê.';
  return (
    <div className={styles.block}>
      <h4 className={styles.subTitle}>Como a busca foi resolvida</h4>
      <InlineNotice tone="info" title="Sem rastro">
        {reason}
      </InlineNotice>
    </div>
  );
}

const onOff = (value: boolean): string => (value ? 'ligado' : 'desligado');

function Resolution({ trace }: { trace: SearchTrace }) {
  const { strategy, parameters } = trace;
  return (
    <div className={styles.block}>
      <h4 className={styles.subTitle}>Como a busca foi resolvida</h4>
      <p className={styles.note}>
        <Term id="lexicalSearch">Busca lexical</Term>: o canal de texto (<Term id="bm25" /> do SQLite FTS5) e o canal de
        símbolos (nomes de código) correm em paralelo e são combinados por Reciprocal Rank Fusion (
        <Term id="rrf" />
        ). Não há embeddings nem busca vetorial. As fórmulas estão em "Entenda as métricas", mais abaixo.
      </p>
      <dl className={styles.facts}>
        <Fact label="Expansão pelo glossário">{onOff(strategy.expansion)}</Fact>
        <Fact label="Segunda rodada, só com nomes de código">{strategy.mentionRound ? 'rodou' : 'não rodou'}</Fact>
        <Fact label="Mapa estrutural">{onOff(strategy.relations)}</Fact>
        <Fact label="Filtro por pasta">{onOff(strategy.scoped)}</Fact>
      </dl>

      {trace.rounds.map((round, index) => (
        <div key={`${round.kind}-${index}`} className={styles.block}>
          <h5 className={styles.subTitle}>Rodada: {roundLabel(round.kind)}</h5>
          <dl className={styles.facts}>
            <TermList label="Termos que foram ao canal lexical" values={round.terms} />
            <TermList label="Acrescentados pelo glossário" values={round.added} />
            <TermList label="Nomes que foram ao canal de símbolos" values={round.symbolNames} />
            <TermList label="Radicais que foram ao canal de símbolos" values={round.symbolStems} />
          </dl>
          <FunnelChart round={round} />
          <div className={styles.tableScroll}>
            <table className={styles.table}>
              <caption>
                Caminho dos candidatos na rodada. A conta fecha: trechos depois da fusão, mais os incluídos pelo mapa,
                menos os eliminados, é igual aos devolvidos mais os que ficaram fora do limite.
              </caption>
              <thead>
                <tr>
                  <th scope="col">Etapa</th>
                  <th scope="col" className={styles.numeric}>
                    Trechos
                  </th>
                  <th scope="col">Observação</th>
                </tr>
              </thead>
              <tbody>
                {roundFunnel(round, parameters.candidatesPerChannel, parameters.perFile).map((step) => (
                  <tr key={step.label}>
                    <th scope="row">{step.label}</th>
                    <td className={styles.numeric}>{step.value}</td>
                    <td className={styles.muted}>{step.hint ?? ''}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <dl className={styles.facts}>
            {Object.entries(round.timingsMs).map(([lap, value]) => (
              <Fact key={lap} label={`Tempo: ${lapLabel(lap)}`}>
                {formatMs(value)}
              </Fact>
            ))}
          </dl>
        </div>
      ))}

      {trace.merge ? (
        <div className={styles.block}>
          <h5 className={styles.subTitle}>Fusão entre as rodadas</h5>
          <dl className={styles.facts}>
            <Fact label="Trechos distintos nas duas rodadas">{trace.merge.candidates}</Fact>
            <Fact label="Eliminados pelo teto por arquivo">{trace.merge.dropped.perFile}</Fact>
            <Fact label="Fora do limite">{trace.merge.dropped.beyondLimit}</Fact>
          </dl>
        </div>
      ) : null}

      <Disclosure summary="Parâmetros do índice nesta busca">
        <dl className={styles.facts}>
          <Fact label="Constante k do RRF">{formatFactor(parameters.rrfK)}</Fact>
          <Fact label="Teto de candidatos por canal">{parameters.candidatesPerChannel}</Fact>
          <Fact label="Teto de trechos por arquivo">{parameters.perFile}</Fact>
          <Fact label="Pesos do BM25 por coluna">
            corpo {formatFactor(parameters.bm25Weights.body)}, termos {formatFactor(parameters.bm25Weights.terms)}
          </Fact>
          <Fact label="Peso do desempate por cobertura">{formatFactor(parameters.coverageWeight)}</Fact>
          <Fact label="Peso de trecho de teste">{formatFactor(parameters.testWeight)}</Fact>
          <Fact label="Peso de trecho só de comentário">{formatFactor(parameters.commentWeight)}</Fact>
          <Fact label="Arquivos de partida do mapa estrutural">{parameters.relationSeeds}</Fact>
          <Fact label="Fator de quem entra pelo mapa">{formatFactor(parameters.relationFactor)}</Fact>
          <Fact label="Reforço de vizinhos">
            {parameters.neighborBoost === 0 ? '0 (desligado)' : formatFactor(parameters.neighborBoost)}
          </Fact>
        </dl>
        <p className={styles.note}>
          São os valores com que o índice rodou esta busca. Mudam só com uma versão nova do Spock Studio.
        </p>
      </Disclosure>
    </div>
  );
}

function Results({ execution }: { execution: SearchExecution }) {
  const trace = execution.trace;
  const traced = new Map<number, SearchTraceResult>((trace?.results ?? []).map((result) => [result.position, result]));

  if (execution.results.length === 0) {
    return (
      <div className={styles.block}>
        <h4 className={styles.subTitle}>Resultados</h4>
        <p className={styles.note}>O índice não devolveu nenhum trecho para esta busca.</p>
      </div>
    );
  }

  return (
    <div className={styles.block}>
      <h4 className={styles.subTitle}>Resultados</h4>
      {/* eslint-disable-next-line jsx-a11y/no-noninteractive-tabindex -- região rolável e rotulada: o foco é o que deixa rolar pelo teclado. */}
      <div className={styles.tableScroll} role="region" aria-label="Resultados da busca" tabIndex={0}>
        <table className={styles.table}>
          <caption>
            Na ordem em que o índice devolveu. O corpo dos trechos não é guardado, e um trecho retido fica sem caminho.
          </caption>
          <thead>
            <tr>
              <th scope="col" className={styles.numeric}>
                Posição
              </th>
              <th scope="col">Trecho</th>
              <th scope="col">Tipo</th>
              <th scope="col">Estado</th>
              {trace ? (
                <>
                  <th scope="col" className={styles.numeric}>
                    Nota final
                  </th>
                  <th scope="col">Canais</th>
                </>
              ) : null}
            </tr>
          </thead>
          <tbody>
            {execution.results.map((result) => {
              const state = deliveryState(result);
              const fromTrace = traced.get(result.position);
              return (
                <tr key={result.position}>
                  <td className={styles.numeric}>{result.position}</td>
                  <th scope="row">
                    {result.path ? (
                      <>
                        <span className={styles.mono}>
                          {result.path}
                          {result.startLine === null ? '' : `:${result.startLine}`}
                        </span>
                        {result.heading ? <div className={styles.muted}>{result.heading}</div> : null}
                      </>
                    ) : (
                      <span className={styles.muted}>Caminho não guardado</span>
                    )}
                  </th>
                  <td>{kindLabel(result.kind)}</td>
                  <td>
                    <StatusChip tone={state.tone}>{state.label}</StatusChip>
                    {state.detail ? <div className={styles.muted}>{state.detail}</div> : null}
                  </td>
                  {trace ? (
                    <>
                      <td className={styles.numeric}>{fromTrace ? formatScore(fromTrace.score) : 'Sem rastro'}</td>
                      <td>{fromTrace ? channelLabel(resultChannels(fromTrace)) : 'Sem rastro'}</td>
                    </>
                  ) : null}
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>

      {trace ? (
        <>
          <p className={styles.note}>
            A nota final é uma soma de parcelas de RRF: maior é melhor. Não é percentual, probabilidade nem
            similaridade, e só ordena os trechos desta busca: notas de buscas diferentes não se comparam. O BM25 aparece
            como o FTS5 o calcula, negativo, e nele menor é melhor; ele só decide a posição no canal lexical.
          </p>
          <div className={styles.block}>
            <h5 className={styles.subTitle}>Resultados por canal</h5>
            <ChannelCounts results={trace.results} />
          </div>
          <div className={styles.block}>
            <h5 className={styles.subTitle}>Composição da nota</h5>
            <CompositionChart results={trace.results} />
            <ul className={styles.plainList} aria-label="Composição da nota de cada resultado">
              {trace.results.map((result) => (
                <li key={result.position}>
                  <Disclosure summary={`Composição da nota do ${result.position}º resultado`}>
                    <Breakdown result={result} />
                  </Disclosure>
                </li>
              ))}
            </ul>
          </div>
          <div className={styles.block}>
            <h5 className={styles.subTitle}>Curva de notas</h5>
            <ScoreCurveChart trace={trace} />
          </div>
        </>
      ) : null}
    </div>
  );
}

function Breakdown({ result }: { result: SearchTraceResult }) {
  return (
    <div className={styles.pass}>
      <dl className={styles.facts}>
        <Fact label="Trecho">
          {result.withheld || !result.filePath ? (
            <span className={styles.muted}>Retido: caminho não guardado</span>
          ) : (
            <span className={styles.mono}>
              {result.filePath}
              {result.startLine === undefined ? '' : `:${result.startLine}`}
            </span>
          )}
        </Fact>
        <Fact label="Nota final">{formatScore(result.score)}</Fact>
        <Fact label="Tipo de fusão">{fusionLabel(result.fusion)}</Fact>
      </dl>
      <p className={styles.note}>{scoreReading(result.fusion)}</p>
      {result.passes.map((pass) => (
        <Pass key={pass.round} pass={pass} fusion={result.fusion} />
      ))}
    </div>
  );
}

function Pass({ pass, fusion }: { pass: SearchTracePass; fusion: string }) {
  const injected = pass.relation !== null && 'injectedBy' in pass.relation;
  return (
    <div className={styles.pass}>
      <h5 className={styles.subTitle}>Na rodada: {roundLabel(pass.round)}</h5>
      <dl className={styles.facts}>
        <Fact label="Posição na rodada">{pass.rank}</Fact>
        <Fact label="Nota na rodada">{formatScore(pass.score)}</Fact>
        {fusion === 'rounds' && pass.rrf !== null ? (
          <Fact label="Parcela desta rodada na nota final">{formatScore(pass.rrf)}</Fact>
        ) : null}
        <Fact label="Canal lexical">
          {pass.lexical
            ? `posição ${pass.lexical.rank}, BM25 bruto ${formatBm25(pass.lexical.bm25)}, parcela de RRF ${formatScore(pass.lexical.rrf)}`
            : 'não achou este trecho'}
        </Fact>
        <Fact label="Canal de símbolos">
          {pass.symbol
            ? `posição ${pass.symbol.rank}, casou por ${tierLabel(pass.symbol.tier)}, parcela de RRF ${formatScore(pass.symbol.rrf)}`
            : 'não achou este trecho'}
        </Fact>
        {pass.coverage ? (
          <Fact label="Desempate por cobertura">
            {pass.coverage.matched} de {plural(pass.coverage.total, 'termo', 'termos')} da consulta no trecho, soma{' '}
            {formatScore(pass.coverage.bonus)}
          </Fact>
        ) : null}
        {pass.matchedTerms ? (
          <Fact label="Termos da consulta no trecho">
            {pass.matchedTerms.length > 0 ? pass.matchedTerms.join(', ') : 'Nenhum'}
          </Fact>
        ) : null}
        {pass.weights ? (
          <Fact label="Pesos aplicados">
            teste × {formatFactor(pass.weights.test)}, comentário × {formatFactor(pass.weights.comment)}
          </Fact>
        ) : null}
        {pass.relation ? (
          <Fact label="Mapa estrutural">
            {injected ? (
              <>
                Entrou sem ter casado com a consulta, puxado por{' '}
                {pass.relation.injectedBy ? (
                  <span className={styles.mono}>{pass.relation.injectedBy}</span>
                ) : (
                  'um arquivo que não foi entregue'
                )}
                . A nota é a de quem o puxou vezes o fator do mapa.
              </>
            ) : pass.relation.gain === undefined ? (
              'Sem efeito registrado'
            ) : (
              `Somou ${formatScore(pass.relation.gain)} por ser vizinho de um dos melhores arquivos`
            )}
          </Fact>
        ) : null}
      </dl>
    </div>
  );
}

function TermList({ label, values }: { label: string; values: readonly string[] | undefined }) {
  return (
    <Fact label={label}>
      {values === undefined ? (
        <span className={styles.muted}>Não guardado</span>
      ) : values.length === 0 ? (
        'Nenhum'
      ) : (
        values.join(', ')
      )}
    </Fact>
  );
}

function Fact({ label, children }: { label: string; children: ReactNode }) {
  return (
    <>
      <dt>{label}</dt>
      <dd>{children}</dd>
    </>
  );
}
