import type { EngineClient } from '@/shared/api';
import { ConfirmGate, ErrorState, InlineNotice, ResourceView } from '@/shared/components';
import { useAction, useAsyncResource } from '@/shared/hooks';
import type { SearchEvalDataset, SearchEvalRun } from '@/shared/schema';
import { plural } from '@/shared/utils';
import { Button, Disclosure } from '@mariliz/ui-kit';
import { useCallback, useEffect, useRef, useState } from 'react';

import { DATASET_EXAMPLE, DATASET_SCHEMA, shortHash } from '../../domain/search/search-evals';
import {
  clearSearchEvals,
  measureSearchEvals,
  readSearchEvalRun,
  readSearchEvals,
  type SearchEvalsOverview
} from '../../service/search-evals-api';
import styles from './search.module.scss';
import { RunView } from './search-eval-run';
import { RunHistory } from './search-eval-history';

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
