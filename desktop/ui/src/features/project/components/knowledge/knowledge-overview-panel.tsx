import type { EngineClient } from '@/shared/api';
import { InlineNotice, LinkButton, StatusChip, SurfaceCard } from '@/shared/components';
import { useAsyncResource, type Resource } from '@/shared/hooks';
import type { KnowledgeView, ProjectKnowledge } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { useCallback, useId, type ReactNode } from 'react';

import type { KnowledgeAreaId } from '../../domain/knowledge-areas';
import {
  summarizeApproved,
  summarizeIndex,
  summarizeSources,
  waitingCandidates
} from '../../domain/knowledge-overview';
import { count } from '../../domain/knowledge-text';
import type { KnowledgeIndex } from '../../hooks/use-knowledge-index';
import { readRegistry } from '../../service/knowledge-registry-api';
import { kindLabel } from '../../domain/knowledge-registry-labels';
import { IndexPanel } from './index-panel';
import styles from './knowledge-overview-panel.module.scss';

/** Quantos candidatos a fila mostra; o resto fica na área "Conhecimento aprovado", onde se decide. */
const QUEUE_LIMIT = 5;

interface OverviewPanelProps {
  index: KnowledgeIndex;
  client: EngineClient;
  projectId: string;
  onOpenArea: (area: KnowledgeAreaId) => void;
}

/**
 * A primeira área do Conhecimento: o que depende da pessoa (candidatos esperando decisão) e, em quatro blocos, o estado do
 * que o Spock sabe. Só o que as outras áreas já leem; cada bloco leva à área onde o assunto se resolve.
 */
export function OverviewPanel({ index, client, projectId, onOpenArea }: OverviewPanelProps) {
  const registry = useAsyncResource(
    useCallback(() => readRegistry(client, projectId), [client, projectId]),
    { keepPrevious: true }
  );

  return (
    <IndexPanel
      index={index}
      title="Visão geral do conhecimento"
      description="O que o Spock sabe deste projeto, o que depende de você e onde olhar em cada caso."
      onReload={registry.reload}
    >
      {(knowledge) => <Overview knowledge={knowledge} registry={registry} onOpenArea={onOpenArea} />}
    </IndexPanel>
  );
}

function Overview({
  knowledge,
  registry,
  onOpenArea
}: {
  knowledge: ProjectKnowledge;
  registry: Resource<KnowledgeView[]>;
  onOpenArea: (area: KnowledgeAreaId) => void;
}) {
  const waiting = registry.status === 'ready' ? waitingCandidates(registry.value) : [];
  const index = summarizeIndex(knowledge);
  const sources = summarizeSources(knowledge);

  return (
    <div className={styles.overview}>
      {waiting.length > 0 ? <WaitingQueue waiting={waiting} onReview={() => onOpenArea('approved')} /> : null}

      <div className={styles.blocks}>
        <StateBlock
          title="Aprovado"
          action="Abrir Conhecimento aprovado"
          onOpen={() => onOpenArea('approved')}
          hint="Só o que você aprovou chega ao contexto dos agentes."
        >
          <ApprovedFigures registry={registry} />
        </StateBlock>

        <StateBlock
          title="Decisões"
          action="Abrir Decisões registradas"
          onOpen={() => onOpenArea('decisions')}
          hint={
            knowledge.memory.documents === 0
              ? 'Nenhuma decisão registrada neste projeto.'
              : 'A lista, com origem e período, está em Decisões registradas.'
          }
        >
          <Figures
            items={[
              { label: 'Total', value: knowledge.memory.documents },
              { label: 'Indexadas', value: knowledge.memory.indexed },
              { label: 'Desatualizadas', value: knowledge.memory.outdated, tone: 'warning' },
              { label: 'Pendentes', value: knowledge.memory.pending, tone: 'info' }
            ]}
          />
        </StateBlock>

        <StateBlock
          title="Fontes"
          action="Abrir Fontes externas"
          onOpen={() => onOpenArea('external')}
          hint={
            sources.total === 0
              ? 'Nenhuma ferramenta vinculada. Itens do GitHub ou do Jira só entram se você autorizar.'
              : 'A decisão de autorizar é de cada vínculo.'
          }
        >
          <Figures
            items={[
              { label: 'Autorizadas', value: `${sources.authorized} de ${sources.total}` },
              { label: 'Não autorizadas', value: sources.total - sources.authorized }
            ]}
          />
        </StateBlock>

        <StateBlock
          title="Índice"
          action="Abrir Arquivos e índice"
          onOpen={() => onOpenArea('files')}
          hint={
            index.read
              ? undefined
              : 'O índice não foi lido agora; os números de indexados aparecem depois de "Atualizar agora".'
          }
        >
          <Figures
            items={[
              {
                label: 'Indexados',
                value: index.read
                  ? `${index.indexed.toLocaleString('pt-BR')} de ${index.allowed.toLocaleString('pt-BR')}`
                  : `Sem leitura (${index.allowed.toLocaleString('pt-BR')} permitidos)`
              },
              { label: 'Avisos', value: index.warnings, tone: index.warnings > 0 ? 'warning' : undefined },
              {
                label: 'Última atualização',
                value: index.lastRefreshAt ? formatEngineDate(index.lastRefreshAt) : 'Nunca atualizado'
              }
            ]}
          />
        </StateBlock>
      </div>
    </div>
  );
}

function WaitingQueue({ waiting, onReview }: { waiting: KnowledgeView[]; onReview: () => void }) {
  const titleId = useId();
  const shown = waiting.slice(0, QUEUE_LIMIT);
  const rest = waiting.length - shown.length;
  return (
    <SurfaceCard as="section" tone="raised" aria-labelledby={titleId} className={styles.queue}>
      <h3 id={titleId} className={styles.queueTitle}>
        Aguardando você
      </h3>
      <p className={styles.muted}>
        {count(waiting.length, 'conhecimento proposto espera', 'conhecimentos propostos esperam')} a sua decisão. Nada
        disso chega aos agentes antes de você aprovar.
      </p>
      <ul className={styles.queueList} aria-label="Conhecimento aguardando aprovação">
        {shown.map((entry) => (
          <li key={entry.id} className={styles.queueItem}>
            <span className={styles.queueName}>{entry.title}</span>
            <span className={styles.muted}>{kindLabel(entry.kind)}</span>
            <span className={styles.muted}>proposto {formatEngineDate(entry.createdAt)}</span>
          </li>
        ))}
      </ul>
      {rest > 0 ? <p className={styles.muted}>e mais {rest}.</p> : null}
      <div>
        <LinkButton onClick={onReview}>Revisar em Conhecimento aprovado</LinkButton>
      </div>
    </SurfaceCard>
  );
}

function StateBlock({
  title,
  action,
  hint,
  onOpen,
  children
}: {
  title: string;
  action: string;
  hint?: string;
  onOpen: () => void;
  children: ReactNode;
}) {
  const id = useId();
  return (
    <SurfaceCard as="section" aria-labelledby={id} className={styles.block}>
      <h3 id={id} className={styles.blockTitle}>
        {title}
      </h3>
      {children}
      {hint ? <p className={styles.muted}>{hint}</p> : null}
      <div className={styles.blockAction}>
        <LinkButton onClick={onOpen}>{action}</LinkButton>
      </div>
    </SurfaceCard>
  );
}

function ApprovedFigures({ registry }: { registry: Resource<KnowledgeView[]> }) {
  if (registry.status === 'loading') return <p className={styles.muted}>Lendo o conhecimento aprovado…</p>;
  if (registry.status === 'error') {
    return <InlineNotice tone="warning">Não foi possível ler o conhecimento aprovado.</InlineNotice>;
  }
  if (registry.value.length === 0) return <p className={styles.muted}>Nenhum conhecimento registrado ainda.</p>;
  const approved = summarizeApproved(registry.value);
  return (
    <Figures
      items={[
        { label: 'Válidos', value: approved.valid, tone: 'success' },
        { label: 'Aguardando', value: approved.waiting, tone: 'info' },
        { label: 'Fora de uso', value: approved.closed }
      ]}
    />
  );
}

interface Figure {
  label: string;
  value: ReactNode;
  tone?: 'success' | 'warning' | 'info';
}

/** Número com nome ao lado: a cor do chip só reforça o que o texto já diz. */
function Figures({ items }: { items: Figure[] }) {
  return (
    <dl className={styles.figures}>
      {items.map((item) => (
        <div key={item.label} className={styles.figure}>
          <dt>{item.label}</dt>
          <dd>
            {item.tone && typeof item.value === 'number' && item.value > 0 ? (
              <StatusChip tone={item.tone}>{item.value}</StatusChip>
            ) : (
              item.value
            )}
          </dd>
        </div>
      ))}
    </dl>
  );
}
