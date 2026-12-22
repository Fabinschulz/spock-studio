import type { EngineClient } from '@/shared/api';
import { LinkButton, SelectInput, StatusChip } from '@/shared/components';
import type { KnowledgeReachItem, KnowledgeReachReport, PathStrength } from '@/shared/schema';
import { Button, type Tone } from '@mariliz/ui-kit';
import { useState } from 'react';

import type { LocatedHit } from '../../domain/brain/brain-content';
import {
  blindSpotText,
  cutText,
  distanceText,
  evidenceText,
  extraLimitations,
  reachSummary,
  REACH_DEFAULT_DEPTH,
  REACH_MAX_DEPTH,
  staleText,
  STRENGTH_LABEL,
  STRENGTH_MEANING,
  viaOf
} from '../../domain/brain/brain-reach';
import { ambiguityText, RELATION_LABEL } from '../../domain/brain/brain-text';
import { count } from '../../domain/knowledge-text';
import { useImpact } from '../../hooks/use-impact';
import styles from './brain.module.scss';

interface ImpactProps {
  client: EngineClient;
  projectId: string;
  /** O arquivo escolhido, como o índice o guarda. */
  path: string;
  /** A chave do índice: quando ele muda, o impacto de antes não vale mais. */
  indexToken: string;
  /** Onde o arquivo está no mapa agora, para dizer se dá para escolhê-lo. */
  locate: (path: string) => LocatedHit;
  onChoose: (hit: LocatedHit) => void;
}

// A cor só reforça a palavra: a faixa sempre vem escrita no chip.
const STRENGTH_TONE: Record<PathStrength, Tone> = { strong: 'neutral', probable: 'info', possible: 'warning' };

const DEPTHS = Array.from({ length: REACH_MAX_DEPTH }, (_, index) => ({
  value: String(index + 1),
  label: index === 0 ? '1 salto (dependentes diretos)' : `${index + 1} saltos`
}));

interface ItemsProps extends Pick<ImpactProps, 'locate' | 'onChoose'> {
  items: readonly KnowledgeReachItem[];
}

function ImpactItems({ items, locate, onChoose }: ItemsProps) {
  return (
    <ul className={styles.list}>
      {items.map((item) => {
        const hit = locate(item.path);
        const via = viaOf(item);
        const candidates =
          item.way.candidates.length > 0
            ? ambiguityText({
                confidence: 'ambiguous',
                candidates: item.way.candidates,
                candidatesTotal: item.way.candidatesTotal
              })
            : null;
        return (
          <li key={item.path}>
            {hit.place === 'outsideCut' ? (
              <span className={styles.mono}>{item.path}</span>
            ) : (
              <LinkButton onClick={() => onChoose(hit)}>{item.path}</LinkButton>
            )}{' '}
            <StatusChip tone={STRENGTH_TONE[item.way.strength]}>{STRENGTH_LABEL[item.way.strength]}</StatusChip>
            <span className={styles.muted}>
              {' '}
              · {distanceText(item.way.distance)} · {RELATION_LABEL[item.kind]}
              {via.length > 0 ? ` · via ${via.join(' > ')}` : ''}
              {hit.place === 'closedModule' ? ' · abre o módulo para escolher' : ''}
              {hit.place === 'outsideCut' ? ' · fora do recorte do mapa' : ''}
            </span>
            {candidates ? <span className={styles.muted}> {candidates}</span> : null}
            {item.way.evidence.length > 0 || item.lines.length > 0 ? (
              <ul className={`${styles.list} ${styles.evidence}`}>
                {item.way.evidence.map((seen) => (
                  <li key={`${seen.file}:${seen.startLine}`} className={styles.muted}>
                    Visto em {evidenceText(seen)}
                  </li>
                ))}
                {item.lines.map((line) => (
                  <li key={line.line} className={`${styles.mono} ${styles.muted}`}>
                    L{line.line}: {line.text}
                  </li>
                ))}
              </ul>
            ) : null}
          </li>
        );
      })}
    </ul>
  );
}

function ImpactResult({
  report,
  locate,
  onChoose
}: Pick<ImpactProps, 'locate' | 'onChoose'> & { report: KnowledgeReachReport }) {
  const { reach } = report;
  const cut = cutText(reach.cut);
  const stale = staleText(reach.stale);
  const strengths = [...new Set([...report.dependents, ...reach.tests].map((item) => item.way.strength))];
  const limitations = extraLimitations(report);

  return (
    <>
      {report.mode === 'none' ? (
        <p className={`${styles.text} ${styles.muted}`}>O mapa não tem este arquivo, então não há o que calcular.</p>
      ) : (
        <p className={`${styles.text} ${styles.muted}`}>Só o que o mapa enxerga: {reachSummary(report)}</p>
      )}
      {stale ? (
        <p className={`${styles.text} ${styles.warning}`} role="status">
          {stale}
        </p>
      ) : null}
      {report.dependents.length > 0 ? (
        <ImpactItems items={report.dependents} locate={locate} onChoose={onChoose} />
      ) : report.mode !== 'none' ? (
        <p className={`${styles.text} ${styles.muted}`}>
          Nenhum arquivo do mapa depende deste. Isso não prova que ninguém o usa: leia os pontos cegos abaixo.
        </p>
      ) : null}
      {reach.tests.length > 0 ? (
        <>
          <p className={`${styles.text} ${styles.muted}`}>
            Testes alcançados: {reach.testsTotal}
            {reach.tests.length < reach.testsTotal ? `, e a lista mostra ${reach.tests.length}` : ''}.
          </p>
          <ImpactItems items={reach.tests} locate={locate} onChoose={onChoose} />
        </>
      ) : null}
      {strengths.length > 0 ? (
        <p className={`${styles.text} ${styles.muted}`}>
          A força é uma faixa, não uma probabilidade:{' '}
          {strengths
            .map((strength) => `${STRENGTH_LABEL[strength].toLowerCase()} (${STRENGTH_MEANING[strength]})`)
            .join('; ')}
          .
        </p>
      ) : null}
      {cut ? (
        <p className={`${styles.text} ${styles.warning}`} role="status">
          {cut}
        </p>
      ) : null}
      {report.withheld > 0 ? (
        <p className={`${styles.text} ${styles.muted}`}>
          {count(report.withheld, 'arquivo ligado pelo mapa ficou', 'arquivos ligados pelo mapa ficaram')} de fora:
          saíram das regras de conhecimento do projeto ou não existem mais.
        </p>
      ) : null}
      <h5 className={styles.sectionTitle}>O que o mapa não vê</h5>
      <ul className={styles.list}>
        {reach.blindSpots.map((spot) => (
          <li key={`${spot.kind}:${spot.where ?? ''}:${spot.detail}`}>{blindSpotText(spot)}</li>
        ))}
        {limitations.map((text) => (
          <li key={text}>{text}</li>
        ))}
      </ul>
    </>
  );
}

/**
 * O impacto do arquivo escolhido, calculado pelo motor (a mesma travessia da `spock_impact`): por dependente, a distância, a força do caminho em
 * palavras, a rota e onde o mapa viu a relação, e sempre o corte, o que mudou depois da indexação e os pontos cegos. Nada aqui parece probabilidade, e
 * "o mapa não respondeu" é um estado que se vê, não uma lista vazia.
 */
export function BrainImpact({ client, projectId, path, indexToken, locate, onChoose }: ImpactProps) {
  const [depth, setDepth] = useState(REACH_DEFAULT_DEPTH);
  const [attempt, setAttempt] = useState(0);
  const impact = useImpact(client, projectId, path, depth, `${indexToken}#${attempt}`);

  return (
    <div className={styles.section}>
      <h4 className={styles.sectionTitle}>Impacto</h4>
      <SelectInput
        label="Seguir até"
        size="small"
        value={String(depth)}
        onChange={(event) => setDepth(Number(event.target.value))}
        options={DEPTHS}
      />
      <div aria-live="polite" aria-busy={impact.status === 'loading'}>
        {impact.status === 'loading' ? (
          <p className={`${styles.text} ${styles.muted}`} role="status">
            Calculando o impacto no mapa...
          </p>
        ) : null}
        {impact.status === 'unavailable' ? (
          <p className={styles.text} role="status">
            O mapa não respondeu: a inteligência local não está ligada, então o impacto não foi calculado.
          </p>
        ) : null}
        {impact.status === 'notIndexed' ? (
          <p className={styles.text} role="status">
            O mapa não respondeu: o projeto ainda não tem índice. Atualize o índice em Conhecimento para calcular o
            impacto.
          </p>
        ) : null}
        {impact.status === 'error' ? (
          <>
            <p className={`${styles.text} ${styles.warning}`} role="alert">
              O mapa não respondeu: {impact.message}
            </p>
            <Button type="button" variant="outlined" size="small" onClick={() => setAttempt((value) => value + 1)}>
              Tentar de novo
            </Button>
          </>
        ) : null}
        {impact.status === 'ready' ? <ImpactResult report={impact.report} locate={locate} onChoose={onChoose} /> : null}
      </div>
    </div>
  );
}
