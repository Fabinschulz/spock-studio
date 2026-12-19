import { formatEngineDate, plural } from '@/shared/utils';

import {
  RELATION_VERB,
  type RecordedDependencies,
  type RecordedFile,
  type RecordedSide,
  type RecordedState
} from '../../domain/impact-dependencies';
import styles from './impact-dependencies.module.scss';

/** Quantos vizinhos cada coluna mostra antes de dizer quantos ficaram de fora. */
const NEIGHBOR_CAP = 6;

const STATE_TEXT: Record<Exclude<RecordedState, 'read'>, string> = {
  unmapped: 'A linguagem deste arquivo não tem extrator: o mapa não vê as relações dele.',
  noExtractor: 'Este arquivo não é código que o mapa leia: o mapa não vê as relações dele.',
  notIndexed: 'Este arquivo não estava mais no índice quando o mapa foi lido: não se sabe das relações dele.',
  notRead: 'As relações deste arquivo não foram lidas (o tempo acabou ou o índice falhou).'
};

/**
 * O que o mapa do projeto registrava dos arquivos citados quando a execução rodou. Uma lista vazia de um arquivo lido diz "nenhuma relação
 * registrada", nunca "sem dependências": o mapa só registra o que consegue provar.
 */
export function RecordedDiagram({ recorded }: { recorded: RecordedDependencies }) {
  return (
    <>
      <p className={styles.note}>
        Lido do mapa do projeto quando a execução rodou ({formatEngineDate(recorded.readAt)}): é o que valia naquela
        hora, não o que vale hoje. Cada seta vai de quem depende para o que é usado.
      </p>
      {recorded.indexComplete ? null : (
        <p className={styles.note} role="status">
          O índice dessa execução estava incompleto (parte do projeto por indexar, inválida ou cortada), então podem
          faltar relações.
        </p>
      )}
      <ul className={styles.files} aria-label="Dependências gravadas na execução">
        {recorded.files.map((file) => (
          <RecordedRow key={file.path} file={file} />
        ))}
      </ul>
      <p className={styles.note}>
        “Nenhuma relação registrada” não prova que o arquivo não tem dependências: o mapa só registra o que consegue
        provar.
      </p>
    </>
  );
}

function RecordedRow({ file }: { file: RecordedFile }) {
  return (
    <li className={styles.file}>
      <RecordedColumn title="Dependem dele" state={file.state} side={file.dependents} />
      <span className={styles.arrow} aria-hidden="true">
        →
      </span>
      <div className={styles.target}>
        <span className={styles.mono}>{file.path}</span>
        {file.state !== 'read' ? <span className={styles.muted}>{STATE_TEXT[file.state]}</span> : null}
        {file.state === 'read' && file.indexedAt ? (
          <span className={styles.muted}>Indexado {formatEngineDate(file.indexedAt)}</span>
        ) : null}
      </div>
      <span className={styles.arrow} aria-hidden="true">
        →
      </span>
      <RecordedColumn title="Ele depende de" state={file.state} side={file.dependencies} />
    </li>
  );
}

function RecordedColumn({ title, state, side }: { title: string; state: RecordedState; side: RecordedSide }) {
  const shown = side.neighbors.slice(0, NEIGHBOR_CAP);
  const hidden = side.total - shown.length;
  return (
    <div className={styles.column}>
      <h4 className={styles.heading}>{title}</h4>
      {state !== 'read' ? (
        <span className={styles.muted}>Sem dado</span>
      ) : side.total === 0 ? (
        <span className={styles.muted}>Nenhuma relação registrada.</span>
      ) : (
        <ul className={styles.list}>
          {shown.map((neighbor) => (
            <li key={`${neighbor.relation}:${neighbor.label}`}>
              <span className={styles.mono}>{neighbor.label}</span>{' '}
              <span className={styles.relation}>({RELATION_VERB[neighbor.relation]})</span>
            </li>
          ))}
          {side.atLeast ? (
            <li className={styles.muted}>
              Pelo menos {plural(side.total, 'dependente', 'dependentes')}; o índice mostra só os primeiros.
            </li>
          ) : hidden > 0 ? (
            <li className={styles.muted}>{plural(hidden, 'outro não mostrado', 'outros não mostrados')}</li>
          ) : null}
        </ul>
      )}
    </div>
  );
}
