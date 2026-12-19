import type { EngineClient } from '@/shared/api';
import { ResourceView } from '@/shared/components';
import { useAsyncResource } from '@/shared/hooks';
import { plural } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useCallback, useState } from 'react';

import {
  RELATION_VERB,
  type DependencyNeighbor,
  type DependencyStatus,
  type FileDependencies,
  type RecordedDependencies
} from '../../domain/impact-dependencies';
import { readDependencies } from '../../service/dependency-api';
import styles from './impact-dependencies.module.scss';
import { RecordedDiagram } from './recorded-dependencies';

/** Quantos vizinhos cada coluna mostra antes de dizer quantos ficaram de fora. */
const NEIGHBOR_CAP = 6;

const STATUS_TEXT: Record<Exclude<DependencyStatus, 'read'>, string> = {
  noModule: 'Este arquivo não está em nenhum módulo do mapa do projeto.',
  outsideCut:
    'O mapa só traz os arquivos de maior grau deste módulo e este ficou de fora: as relações dele não foram lidas.',
  unmapped: 'A linguagem deste arquivo não tem extrator: o mapa não vê as relações dele.'
};

interface ImpactDependenciesProps {
  client: EngineClient;
  projectId: string;
  /** Os arquivos do projeto que o impacto técnico cita. */
  paths: readonly string[];
  /** O que o motor gravou no momento da execução; `null` em execução de antes dessa gravação. */
  recorded: RecordedDependencies | null;
}

/**
 * De quem os arquivos citados no impacto dependem e quem depende deles. O principal é o que o motor gravou quando a execução rodou; o
 * mapa de agora fica como leitura à parte, só quando a pessoa pede, porque cada módulo é uma consulta ao índice. O que o mapa não sabe
 * aparece dito, nunca como ausência de dependências.
 */
export function ImpactDependencies({ client, projectId, paths, recorded }: ImpactDependenciesProps) {
  const mapPaths = recorded ? recorded.files.map((file) => file.path) : paths;
  if (!recorded && paths.length === 0) return null;
  return (
    <div className={styles.dependencies}>
      {recorded ? (
        <RecordedDiagram recorded={recorded} />
      ) : (
        <p className={styles.note}>
          Esta execução foi feita antes de o motor gravar as dependências, então o que valia quando ela rodou não ficou
          guardado.
        </p>
      )}
      <CurrentMap client={client} projectId={projectId} paths={mapPaths} alongside={recorded !== null} />
    </div>
  );
}

function CurrentMap({
  client,
  projectId,
  paths,
  alongside
}: Pick<ImpactDependenciesProps, 'client' | 'projectId'> & { paths: readonly string[]; alongside: boolean }) {
  const [open, setOpen] = useState(false);
  const label = alongside ? 'o mapa de agora' : 'as dependências dos arquivos citados';
  return (
    <div>
      <Button type="button" variant="outlined" aria-expanded={open} onClick={() => setOpen(!open)}>
        {open ? `Esconder ${label}` : `Ver ${alongside ? 'também ' : ''}${label}`}
      </Button>
      {open ? <DependencyDiagram client={client} projectId={projectId} paths={paths} /> : null}
    </div>
  );
}

function DependencyDiagram({
  client,
  projectId,
  paths
}: Pick<ImpactDependenciesProps, 'client' | 'projectId'> & { paths: readonly string[] }) {
  // A lista chega nova a cada render da tela; a chave é o que decide se é preciso ler de novo.
  const key = paths.join('\n');
  const reading = useAsyncResource(
    useCallback(() => readDependencies(client, projectId, key.split('\n')), [client, projectId, key])
  );
  return (
    <ResourceView
      resource={reading}
      loading="Lendo as relações no mapa do projeto…"
      fallbackError="Não foi possível ler as relações no mapa do projeto."
    >
      {(value) =>
        value.state === 'read' ? (
          <>
            <p className={styles.note}>
              Lido do mapa do projeto (importações, usos e testes). Cada seta vai de quem depende para o que é usado; a
              lista vem do índice de agora, não do momento da execução.
            </p>
            <ul className={styles.files} aria-label="Dependências dos arquivos citados no impacto">
              {value.files.map((file) => (
                <FileRow key={file.path} file={file} />
              ))}
            </ul>
          </>
        ) : (
          <p className={styles.note} role="status">
            {value.state === 'unavailable'
              ? 'A inteligência local não está ligada, então o mapa do projeto não foi lido.'
              : 'O projeto ainda não tem índice, então não há mapa para consultar.'}
          </p>
        )
      }
    </ResourceView>
  );
}

function FileRow({ file }: { file: FileDependencies }) {
  return (
    <li className={styles.file}>
      <Neighbors
        title="Dependem dele"
        status={file.status}
        neighbors={file.dependents}
        empty="Nenhum arquivo ou módulo registrado."
      />
      <span className={styles.arrow} aria-hidden="true">
        →
      </span>
      <div className={styles.target}>
        <span className={styles.mono}>{file.path}</span>
        {file.module ? <span className={styles.muted}>Módulo {file.module === '.' ? 'raiz' : file.module}</span> : null}
        {file.status !== 'read' ? <span className={styles.muted}>{STATUS_TEXT[file.status]}</span> : null}
      </div>
      <span className={styles.arrow} aria-hidden="true">
        →
      </span>
      <Neighbors
        title="Ele depende de"
        status={file.status}
        neighbors={file.dependencies}
        empty="Nenhum arquivo ou módulo registrado."
      />
    </li>
  );
}

function Neighbors({
  title,
  status,
  neighbors,
  empty
}: {
  title: string;
  status: DependencyStatus;
  neighbors: readonly DependencyNeighbor[];
  empty: string;
}) {
  const shown = neighbors.slice(0, NEIGHBOR_CAP);
  const hidden = neighbors.length - shown.length;
  return (
    <div className={styles.column}>
      <h4 className={styles.heading}>{title}</h4>
      {status !== 'read' ? (
        <span className={styles.muted}>Sem dado</span>
      ) : neighbors.length === 0 ? (
        <span className={styles.muted}>{empty}</span>
      ) : (
        <ul className={styles.list}>
          {shown.map((neighbor) => (
            <li key={`${neighbor.relation}:${neighbor.scope}:${neighbor.label}`}>
              <span className={neighbor.scope === 'file' ? styles.mono : undefined}>
                {neighbor.scope === 'module' ? `Módulo ${neighbor.label}` : neighbor.label}
              </span>{' '}
              <span className={styles.relation}>({RELATION_VERB[neighbor.relation]})</span>
            </li>
          ))}
          {hidden > 0 ? (
            <li className={styles.muted}>{plural(hidden, 'outro não mostrado', 'outros não mostrados')}</li>
          ) : null}
        </ul>
      )}
    </div>
  );
}
