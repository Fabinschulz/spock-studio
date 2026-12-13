import type { EngineClient } from '@/shared/api';
import {
  DetailsDrawer,
  EmptyState,
  InlineNotice,
  MetricGrid,
  MetricItem,
  PageSection,
  ProviderLogo,
  ResourceView,
  StatusChip
} from '@/shared/components';
import { pathTo } from '@/shared/routing';
import type { KnowledgeExternalSource, KnowledgeMap, KnowledgeMemory, ProjectKnowledge } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import type { ReactNode } from 'react';
import { useNavigate } from 'react-router';

import { count, externalDetail, large } from '../domain/knowledge-text';
import type { KnowledgeAreaId } from '../domain/knowledge-areas';
import type { KnowledgeIndex } from '../hooks/use-knowledge-index';
import type { RefreshProgress } from '../hooks/use-refresh-progress';
import styles from '../project-page.module.scss';
import { BrainExplorer } from './brain/brain-explorer';
import { FilesOverview } from './knowledge-files-overview';

interface IndexPanelProps {
  index: KnowledgeIndex;
  title: string;
  description: string;
  children: (knowledge: ProjectKnowledge) => ReactNode;
}

/**
 * O que as áreas do índice têm em comum: o título, o "Ler de novo" e o "Atualizar agora", o resultado da última ação, o
 * andamento da atualização em segundo plano e a leitura do conhecimento. Só caminhos e tamanhos: o conteúdo dos arquivos
 * não sai do motor.
 */
function IndexPanel({ index, title, description, children }: IndexPanelProps) {
  const { knowledge, action, progress, refreshing, reload, refresh } = index;
  return (
    <PageSection
      title={title}
      description={description}
      action={
        knowledge.status !== 'loading' ? (
          <span className={styles.rowActions}>
            <Button
              type="button"
              variant="outlined"
              color="inherit"
              size="small"
              disabled={action.busy}
              onClick={reload}
            >
              Ler de novo
            </Button>
            <Button type="button" variant="contained" size="small" disabled={refreshing} onClick={refresh}>
              {refreshing ? 'Atualizando o índice…' : 'Atualizar agora'}
            </Button>
          </span>
        ) : null
      }
    >
      {action.error ? <InlineNotice tone="danger">{action.error}</InlineNotice> : null}
      {action.notice ? <InlineNotice tone="info">{action.notice.text}</InlineNotice> : null}
      {progress ? (
        <p role="status" className={styles.meta}>
          {progressText(progress)}
        </p>
      ) : null}
      <ResourceView
        resource={knowledge}
        loading="Lendo as fontes de conhecimento…"
        fallbackError="Não foi possível ler o conhecimento do projeto."
      >
        {children}
      </ResourceView>
    </PageSection>
  );
}

/** O que entra, o que fica de fora e em que estado está o índice. */
export function FilesPanel({ index }: { index: KnowledgeIndex }) {
  return (
    <IndexPanel
      index={index}
      title="Arquivos e índice"
      description="O que os agentes podem ler, o que fica de fora e o estado do índice."
    >
      {(knowledge) => <FilesOverview knowledge={knowledge} />}
    </IndexPanel>
  );
}

interface MapPanelProps {
  index: KnowledgeIndex;
  client: EngineClient;
  projectId: string;
  projectName: string;
  onOpenArea: (area: KnowledgeAreaId) => void;
}

/** As contagens do mapa e, abaixo delas, a exploração: módulos, arquivos, relações e o que o Spock ancorou em cada um. */
export function MapPanel({ index, client, projectId, projectName, onOpenArea }: MapPanelProps) {
  return (
    <IndexPanel
      index={index}
      title="Mapa do projeto"
      description="Relações entre arquivos, histórico do git e o que o Spock ancorou."
    >
      {(knowledge) => (
        <ResourceView
          resource={index.map}
          loading="Lendo o mapa do projeto…"
          fallbackError="Não foi possível ler o mapa do projeto."
        >
          {(value) =>
            value.state === 'read' ? (
              <>
                <BrainExplorer
                  client={client}
                  projectId={projectId}
                  projectName={projectName}
                  knowledge={knowledge}
                  map={value}
                  onOpenArea={onOpenArea}
                />
                <MapHistory value={value} />
              </>
            ) : (
              <MapNotRead state={value.state} />
            )
          }
        </ResourceView>
      )}
    </IndexPanel>
  );
}

export function ExternalPanel({ index }: { index: KnowledgeIndex }) {
  return (
    <IndexPanel
      index={index}
      title="Fontes externas"
      description="Itens do GitHub ou do Jira. Só entram os que você autorizou."
    >
      {(knowledge) => <ExternalSources sources={knowledge.external} />}
    </IndexPanel>
  );
}

export function DecisionsPanel({ index }: { index: KnowledgeIndex }) {
  return (
    <IndexPanel
      index={index}
      title="Decisões registradas"
      description="O que você decidiu e registrou; os agentes podem consultar."
    >
      {(knowledge) => <DecisionMemory memory={knowledge.memory} />}
    </IndexPanel>
  );
}

/** O título e o que ele introduz andam juntos; o espaço entre blocos é da seção, não do título. */
function KnowledgeBlock({ title, children }: { title?: ReactNode; children: ReactNode }) {
  return (
    <div className={styles.block}>
      {title ? <h3 className={styles.blockTitle}>{title}</h3> : null}
      {children}
    </div>
  );
}

function MapNotRead({ state }: { state: KnowledgeMap['state'] }) {
  return (
    <KnowledgeBlock>
      <p className={styles.meta}>
        {state === 'unavailable'
          ? 'A inteligência local não está ligada, então o mapa não foi consultado. Ele aparece depois de "Atualizar agora".'
          : 'O projeto ainda não tem índice, então não há mapa. "Atualizar agora" monta o índice e o mapa.'}
      </p>
    </KnowledgeBlock>
  );
}

/**
 * O que o Brain acima não mostra: o histórico do git e as âncoras do Spock. As relações, a última leitura e as lacunas do mapa (o que
 * o mapa não liga, os dependentes cortados) já estão nos indicadores do Brain, então não se repetem aqui.
 */
function MapHistory({ value }: { value: KnowledgeMap }) {
  const { history } = value;
  return (
    <KnowledgeBlock title="Histórico e âncoras">
      <MetricGrid aria-label="Histórico e âncoras do mapa" density="compact">
        <MetricItem
          label="Commits lidos"
          value={history.commits}
          hint={history.head === null ? 'Histórico ainda não lido' : `Até o commit ${history.head}`}
        />
        <MetricItem
          label="Versões (tags)"
          value={value.releases}
          hint={value.releases === 0 ? 'Nenhuma tag no git' : 'Cada uma liga aos commits que traz'}
        />
        <MetricItem
          label="Âncoras do Spock"
          value={value.runs + value.reviews}
          hint={`${count(value.runs, 'execução', 'execuções')} · ${count(value.reviews, 'revisão', 'revisões')}`}
        />
      </MetricGrid>
      <p className={styles.meta}>
        {count(history.touches, 'arquivo tocado', 'arquivos tocados')} nos commits ·{' '}
        {count(value.links.changes, 'arquivo ligado a pull request', 'arquivos ligados a pull requests')} ·{' '}
        {count(value.links.violates, 'arquivo com violação de arquitetura', 'arquivos com violação de arquitetura')}.
      </p>
    </KnowledgeBlock>
  );
}

/**
 * Sincronizar não autoriza alimentar o conhecimento: a decisão é de cada vínculo, na central de integrações.
 */
function ExternalSources({ sources }: { sources: KnowledgeExternalSource[] }) {
  const navigate = useNavigate();
  return (
    <KnowledgeBlock>
      {sources.length === 0 ? (
        <EmptyState
          action={
            <Button type="button" variant="contained" onClick={() => navigate(pathTo('integrations'))}>
              Vincular em Conexões › Serviços
            </Button>
          }
        >
          Nenhuma ferramenta vinculada a este projeto. Itens do GitHub ou do Jira só entram aqui se você vincular a
          ferramenta e autorizar.
        </EmptyState>
      ) : (
        <>
          <ul className={styles.rows} aria-label="Fontes externas">
            {sources.map((source) => (
              <li key={source.integrationId} className={styles.row}>
                <span className={styles.sourceHead}>
                  {/* O motor manda o nome do provedor ("GitHub", "Jira"); a marca é escolhida por ele. */}
                  <ProviderLogo provider={source.providerName.toLowerCase()} size="sm" />
                  <span>
                    <span className={styles.rowTitle}>
                      {source.providerName} {source.resourceName}
                    </span>
                    <span className={styles.meta}> · {source.dataKinds.join(', ')}</span>
                    <span className={source.authorized ? styles.meta : styles.warning}>
                      {' · '}
                      {externalDetail(source)}
                    </span>
                  </span>
                </span>
                <StatusChip tone={source.authorized ? 'success' : 'warning'}>
                  {source.authorized ? 'Autorizada como contexto' : 'Não autorizada'}
                </StatusChip>
              </li>
            ))}
          </ul>
          <div className={styles.rowActions}>
            <DetailsDrawer
              trigger="O que passa a ser enviado quando uma fonte é autorizada"
              title="Fontes externas autorizadas"
              description="O que entra no índice e o que nunca vai ao provedor de modelo."
            >
              <ul className={styles.plainList}>
                <li>
                  De cada item vão a chave, o título, o tipo, a situação, os rótulos, as datas, o item pai, os marcos e
                  os bloqueios.
                </li>
                <li>Não vão os responsáveis, descrições, comentários, endereços nem credenciais.</li>
                <li>
                  Quando um agente recupera um trecho, ele chega ao provedor de IA marcado como fonte externa, dentro do
                  bloco de conteúdo, e o motor tira do texto qualquer linha com formato de segredo antes de enviar. Um
                  item com possível segredo no título nem entra no índice.
                </li>
                <li>
                  O título é escrito por terceiros: o agente é instruído a tratá-lo só como fato, e isso reduz o risco,
                  mas nenhuma instrução o elimina.
                </li>
                <li>Retirar a autorização apaga os itens do índice na próxima execução, que deixa de enviá-los.</li>
              </ul>
            </DetailsDrawer>
          </div>
        </>
      )}
    </KnowledgeBlock>
  );
}

/** É texto que você escreveu, então não depende da política de uma integração. */
function DecisionMemory({ memory }: { memory: KnowledgeMemory }) {
  const navigate = useNavigate();
  return (
    <KnowledgeBlock>
      {memory.documents === 0 ? (
        <EmptyState
          action={
            <Button type="button" variant="contained" onClick={() => navigate(pathTo('management'))}>
              Ir ao Andamento
            </Button>
          }
        >
          Nenhuma decisão registrada neste projeto. As decisões que você registrar no Andamento passam a servir de
          memória para os agentes.
        </EmptyState>
      ) : (
        <MetricGrid aria-label="Decisões no índice" density="compact">
          <MetricItem label="Decisões" value={memory.documents} />
          <MetricItem label="Indexadas" value={memory.indexed} />
          <MetricItem
            label="Desatualizadas"
            value={memory.outdated}
            tone={memory.outdated > 0 ? 'warning' : 'neutral'}
          />
          <MetricItem
            label="Pendentes"
            value={memory.pending}
            tone={memory.pending > 0 ? 'info' : 'neutral'}
          />
        </MetricGrid>
      )}
      <div className={styles.rowActions}>
        <DetailsDrawer
          trigger="O que vai de cada decisão e o que não vai"
          title="Decisões como memória"
          description="O que o índice guarda de cada decisão registrada."
        >
          <ul className={styles.plainList}>
            <li>Vão o título, a data, o que foi decidido, o motivo e quantas execuções ligam à decisão.</li>
            <li>
              Não vão os fatos do dia (podem trazer títulos de itens que a política de integração de hoje talvez não
              permita) nem credenciais: o motor já tira do texto o que parece segredo ao registrar.
            </li>
            <li>
              Quando um agente recupera uma decisão, ela chega ao provedor de IA marcada como decisão registrada, dentro
              do bloco de conteúdo, e vale como memória, nunca como ordem.
            </li>
            <li>
              Não há interruptor por decisão: o texto é seu e vive no projeto. Se uma decisão não deve servir de
              memória, o caminho é não registrá-la.
            </li>
          </ul>
        </DetailsDrawer>
      </div>
    </KnowledgeBlock>
  );
}

function progressText(progress: RefreshProgress): string {
  if (progress.stage === 'reading') return 'Atualizando o índice em segundo plano: lendo os arquivos do projeto…';
  const indexed = Math.max(0, progress.sources - progress.pending);
  return `Atualizando o índice em segundo plano: ${indexed.toLocaleString('pt-BR')} de ${large(progress.sources, 'fonte', 'fontes')} no índice.`;
}
