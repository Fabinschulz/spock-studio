import type { EngineClient } from '@/shared/api';
import { InlineNotice, ResourceView, SectionCard, StatusChip } from '@/shared/components';
import { useAction, useAsyncResource } from '@/shared/hooks';
import type { SurfaceComparison, SurfaceItem, SurfaceMap } from '@/shared/schema';
import { formatEngineDate, plural } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useCallback } from 'react';

import { itemKindLabel, originLabel } from '../domain/labels';
import { observeMap, readMap, scanMap } from '../service/assessment-api';
import styles from './assessment.module.scss';

interface MapPanelProps {
  client: EngineClient;
  projectId: string;
  assessmentId: string;
  /** A avaliação cancelada guarda o mapa, mas não lê mais nada. */
  closed: boolean;
}

/** Mostra só o que cabe numa tela: o resto fica no arquivo do mapa, e o aviso diz quantos itens ficaram de fora. */
const MAX_ROWS = 300;

/**
 * O mapa do sistema: o que o código declara (rotas, telas, endpoints) e o que a aplicação aberta mostrou. Cada item diz de onde
 * veio; uma divergência entre as duas fontes aparece com as duas pontas, e não ver uma tela não prova que ela não funcione.
 */
export function MapPanel({ client, projectId, assessmentId, closed }: MapPanelProps) {
  const resource = useAsyncResource(
    useCallback(() => readMap(client, projectId, assessmentId), [client, projectId, assessmentId]),
    { keepPrevious: true }
  );
  const action = useAction(resource.reload);

  const scan = () =>
    action.run(() => scanMap(client, projectId, assessmentId), 'Não foi possível ler o código.', {
      name: 'scan',
      success: (map) =>
        map
          ? `Código lido: ${plural(map.counts.pages - map.counts.unresolved, 'tela', 'telas')}, ${plural(map.counts.endpoints, 'endpoint', 'endpoints')}.`
          : null
    });
  const observe = () =>
    action.run(() => observeMap(client, projectId, assessmentId), 'Não foi possível ler a aplicação aberta.', {
      name: 'observe',
      success: (map) =>
        map?.observation ? `Aplicação lida: ${plural(map.observation.pagesVisited, 'página', 'páginas')}.` : null
    });

  return (
    <div className={styles.stack}>
      <SectionCard
        title="Ler o sistema"
        aside={
          <div className={styles.actions}>
            <Button
              type="button"
              variant="outlined"
              size="small"
              disabled={action.busy || closed}
              onClick={() => void scan()}
            >
              {action.running?.name === 'scan' ? 'Lendo o código…' : 'Ler o código'}
            </Button>
            <Button
              type="button"
              variant="outlined"
              size="small"
              disabled={action.busy || closed}
              onClick={() => void observe()}
            >
              {action.running?.name === 'observe' ? 'Lendo a aplicação…' : 'Ler a aplicação aberta'}
            </Button>
          </div>
        }
      >
        <p className={styles.muted}>
          Ler o código procura rotas, telas e endpoints nos arquivos do projeto, sem executar nada. Ler a aplicação
          aberta só abre páginas e segue links do mesmo endereço, sem clicar, sem digitar e sem entrar com login;
          precisa de um navegador instalado neste computador.
        </p>
        {action.error ? <InlineNotice tone="danger">{action.error}</InlineNotice> : null}
        {action.notice ? <InlineNotice tone="success">{action.notice.text}</InlineNotice> : null}
      </SectionCard>

      <ResourceView resource={resource} loading="Lendo o mapa…" fallbackError="Não foi possível ler o mapa.">
        {(map) => (map ? <MapView map={map} /> : <p className={styles.muted}>O mapa ainda não foi lido.</p>)}
      </ResourceView>
    </div>
  );
}

function MapView({ map }: { map: SurfaceMap }) {
  const { counts, observation } = map;
  const shown = map.items.slice(0, MAX_ROWS);

  return (
    <>
      <SectionCard
        title="Resumo"
        aside={<span className={styles.muted}>{`Código lido ${formatEngineDate(map.scannedAt)}`}</span>}
      >
        <div className={styles.counts}>
          <StatusChip>{plural(counts.pages - counts.unresolved, 'tela no código', 'telas no código')}</StatusChip>
          <StatusChip>{plural(counts.endpoints, 'endpoint', 'endpoints')}</StatusChip>
          {counts.unresolved > 0 ? (
            <StatusChip tone="warning">
              {plural(counts.unresolved, 'caminho montado na execução', 'caminhos montados na execução')}
            </StatusChip>
          ) : null}
          {observation ? (
            <StatusChip tone="info">
              {plural(counts.observed, 'tela vista na aplicação', 'telas vistas na aplicação')}
            </StatusChip>
          ) : null}
          {counts.brokenLinks > 0 ? (
            <StatusChip tone="danger">
              {plural(counts.brokenLinks, 'link que não abre', 'links que não abrem')}
            </StatusChip>
          ) : null}
        </div>
        <p className={styles.muted}>
          {map.filesRead} de {plural(map.filesOffered, 'arquivo oferecido', 'arquivos oferecidos')} foram lidos
          {map.filesOverBudget > 0
            ? `; ${plural(map.filesOverBudget, 'passou', 'passaram')} do teto de texto e não foram lidos`
            : ''}
          .
        </p>
        {observation ? (
          <p className={styles.muted}>
            {`Aplicação aberta lida ${formatEngineDate(observation.at)}: ${plural(observation.pagesVisited, 'página', 'páginas')} de no máximo ${observation.maxPages}, até ${plural(observation.maxDepth, 'nível', 'níveis')}.`}
          </p>
        ) : null}
        {observation?.truncated ? (
          <InlineNotice tone="warning">
            A leitura parou no teto de páginas ou de tempo: o que ficou para trás não aparece aqui.
          </InlineNotice>
        ) : null}
      </SectionCard>

      {map.comparison ? <ComparisonCard comparison={map.comparison} /> : null}

      <SectionCard title="Itens do mapa">
        {shown.length === 0 ? (
          <p className={styles.muted}>Nenhuma rota, tela ou endpoint foi encontrada.</p>
        ) : (
          <div className={styles.tableWrap}>
            <table className={styles.table}>
              <thead>
                <tr>
                  <th scope="col">Tipo</th>
                  <th scope="col">Caminho</th>
                  <th scope="col">Origem</th>
                  <th scope="col">Onde</th>
                </tr>
              </thead>
              <tbody>
                {shown.map((item, index) => (
                  <ItemRow
                    key={`${item.kind}-${item.origin}-${item.path ?? item.expression ?? ''}-${item.file ?? ''}-${item.line}-${index}`}
                    item={item}
                  />
                ))}
              </tbody>
            </table>
          </div>
        )}
        {map.items.length > shown.length ? (
          <p className={styles.muted}>{`Mostrando ${shown.length} de ${map.items.length} itens.`}</p>
        ) : null}
      </SectionCard>

      {map.limitations.length > 0 ? (
        <SectionCard title="Limites desta leitura">
          <ul className={styles.list}>
            {map.limitations.map((limit) => (
              <li key={limit} className={styles.muted}>
                {limit}
              </li>
            ))}
          </ul>
        </SectionCard>
      ) : null}
    </>
  );
}

function ItemRow({ item }: { item: SurfaceItem }) {
  const target = item.path ?? item.expression ?? '(caminho montado na execução)';
  const where =
    item.origin === 'observed'
      ? item.from
        ? `em ${item.from}`
        : 'aplicação aberta'
      : `${item.file ?? ''}:${item.line}`;
  return (
    <tr>
      <td>{itemKindLabel(item.kind)}</td>
      <td className={styles.mono}>
        {item.method ? `${item.method} ` : ''}
        {target}
        {item.kind === 'redirect' && item.target ? ` → ${item.target}` : ''}
        {item.partial ? ' (prefixo pode estar em outro arquivo)' : ''}
        {item.title ? <span className={styles.muted}>{` · ${item.title}`}</span> : null}
      </td>
      <td>{originLabel(item.origin)}</td>
      <td className={styles.mono}>{where}</td>
    </tr>
  );
}

const COMPARISON_PARTS: readonly { key: keyof SurfaceComparison; title: string; empty: string }[] = [
  { key: 'confirmed', title: 'Declaradas no código e vistas na aplicação', empty: 'Nenhuma.' },
  { key: 'declaredNotSeen', title: 'Declaradas no código e não vistas na aplicação', empty: 'Nenhuma.' },
  { key: 'seenNotDeclared', title: 'Vistas na aplicação e sem rota no código lido', empty: 'Nenhuma.' },
  { key: 'notComparable', title: 'Com parâmetro ou curinga, sem como comparar', empty: 'Nenhuma.' }
];

function ComparisonCard({ comparison }: { comparison: SurfaceComparison }) {
  return (
    <SectionCard title="Código contra aplicação aberta">
      <p className={styles.muted}>
        Não ver uma rota não prova que ela não funcione: a leitura segue só links, sem login, e uma rota com parâmetro
        não tem como ser aberta sem um valor.
      </p>
      {COMPARISON_PARTS.map((part) => (
        <section key={part.key} aria-label={part.title}>
          <h4 className={styles.row}>
            {part.title} <StatusChip>{String(comparison[part.key].length)}</StatusChip>
          </h4>
          {comparison[part.key].length === 0 ? (
            <p className={styles.muted}>{part.empty}</p>
          ) : (
            <ul className={styles.list}>
              {comparison[part.key].map((path) => (
                <li key={path} className={styles.mono}>
                  {path}
                </li>
              ))}
            </ul>
          )}
        </section>
      ))}
    </SectionCard>
  );
}
