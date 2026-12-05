import type { EngineClient } from '@/shared/api';
import { DetailsDrawer, InlineNotice, PageSection, ResourceView, StatusChip, SurfaceCard } from '@/shared/components';
import { pathTo } from '@/shared/routing';
import type { KnowledgeExternalSource, KnowledgeMap, KnowledgeMemory, ProjectKnowledge } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import type { ReactNode } from 'react';
import { Link } from 'react-router';

import {
  count,
  cutText,
  externalDetail,
  FILE_STATE_LABEL,
  indexSummary,
  INDEX_STATE_TEXT,
  lastRefreshText,
  large
} from '../domain/knowledge-text';
import type { KnowledgeAreaId } from '../domain/knowledge-areas';
import type { KnowledgeIndex } from '../hooks/use-knowledge-index';
import type { RefreshProgress } from '../hooks/use-refresh-progress';
import styles from '../project-page.module.scss';
import { BrainExplorer } from './brain/brain-explorer';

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
            <Button type="button" variant="outlined" size="small" disabled={action.busy} onClick={reload}>
              Ler de novo
            </Button>
            <Button type="button" variant="outlined" size="small" disabled={refreshing} onClick={refresh}>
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
      description="O que os agentes podem ler do projeto, o que fica de fora e em que estado está o índice."
    >
      {(knowledge) => <FilesContent knowledge={knowledge} />}
    </IndexPanel>
  );
}

function FilesContent({ knowledge }: { knowledge: ProjectKnowledge }) {
  const authorized = knowledge.external.filter((source) => source.authorized).length;

  return (
    <>
      <ul className={styles.metrics} aria-label="Resumo do conhecimento">
        <MetricCard
          label="Arquivos"
          value={knowledge.allowed}
          hint={knowledge.allowed === 0 ? 'Nenhum permitido' : 'Podem alimentar o contexto'}
        />
        <MetricCard
          label="No índice"
          value={knowledge.indexState === 'read' ? knowledge.indexed : 'Sem dados'}
          hint={
            knowledge.indexState === 'read'
              ? `${knowledge.outdated} desatualizado(s) · ${knowledge.pending} pendente(s)`
              : 'Índice não consultado'
          }
        />
        <MetricCard
          label="Fontes externas"
          value={knowledge.external.length}
          hint={knowledge.external.length === 0 ? 'Nenhuma vinculada' : `${authorized} autorizada(s) como contexto`}
        />
        <MetricCard
          label="Decisões"
          value={knowledge.memory.documents}
          hint={knowledge.memory.documents === 0 ? 'Nenhuma registrada' : 'Memória do projeto'}
        />
      </ul>

      <p className={styles.meta}>
        {knowledge.allowed === 1
          ? '1 arquivo pode alimentar o contexto dos agentes.'
          : `${knowledge.allowed} arquivos podem alimentar o contexto dos agentes.`}{' '}
        {knowledge.indexState === 'read' ? indexSummary(knowledge) : INDEX_STATE_TEXT[knowledge.indexState]}
      </p>

      <p className={knowledge.lastRefresh && knowledge.lastRefresh.pending > 0 ? styles.warning : styles.meta}>
        {lastRefreshText(knowledge.lastRefresh ?? null)}
      </p>

      {knowledge.cut.count > 0 ? <p className={styles.warning}>{cutText(knowledge.cut)}</p> : null}

      <div className={styles.blocks}>
        <DeclaredRules include={knowledge.include} exclude={knowledge.exclude} />
        <ExcludedFiles groups={knowledge.excluded} />
        <IncludedFiles files={knowledge.files} allowed={knowledge.allowed} />
      </div>
    </>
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
      description="Quem usa quem: as relações entre arquivos, o histórico do git e o que o Spock ancorou."
    >
      {(knowledge) => (
        <ResourceView
          resource={index.map}
          loading="Lendo o mapa do projeto…"
          fallbackError="Não foi possível ler o mapa do projeto."
        >
          {(value) => (
            <>
              <StructureMap value={value} />
              {value.state === 'read' ? (
                <BrainExplorer
                  client={client}
                  projectId={projectId}
                  projectName={projectName}
                  knowledge={knowledge}
                  map={value}
                  onOpenArea={onOpenArea}
                />
              ) : null}
            </>
          )}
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
      description="Itens sincronizados do GitHub ou do Jira. Só entram como contexto os que você autorizou."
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
      description="A memória do projeto: o que você decidiu e registrou, e que os agentes podem consultar."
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

function DeclaredRules({ include, exclude }: { include: string[]; exclude: string[] }) {
  return (
    <KnowledgeBlock title="Regras na declaração do projeto">
      {include.length === 0 && exclude.length === 0 ? (
        <p className={styles.meta}>Nenhuma regra declarada: entra todo arquivo permitido pelas proteções abaixo.</p>
      ) : (
        <ul className={styles.plainList}>
          {include.length > 0 ? (
            <li>
              <span className={styles.rowTitle}>Só entram:</span>{' '}
              <span className={styles.mono}>{include.join(', ')}</span>
            </li>
          ) : null}
          {exclude.length > 0 ? (
            <li>
              <span className={styles.rowTitle}>Nunca entram:</span>{' '}
              <span className={styles.mono}>{exclude.join(', ')}</span>
            </li>
          ) : null}
        </ul>
      )}
    </KnowledgeBlock>
  );
}

function ExcludedFiles({ groups }: { groups: ProjectKnowledge['excluded'] }) {
  return (
    <KnowledgeBlock title="Fora do conhecimento">
      {groups.length === 0 ? (
        <p className={styles.meta}>Nenhum arquivo ficou de fora.</p>
      ) : (
        <ul className={styles.rows} aria-label="Arquivos fora do conhecimento">
          {groups.map((group) => (
            <li key={group.reason} className={styles.row}>
              <span>
                <span className={styles.rowTitle}>{group.label}</span>
                <span className={styles.meta}>
                  {' '}
                  · {group.examples.join(', ')}
                  {group.count > group.examples.length ? ', …' : ''}
                </span>
              </span>
              <span className={styles.end}>{group.count}</span>
            </li>
          ))}
        </ul>
      )}
    </KnowledgeBlock>
  );
}

function IncludedFiles({ files, allowed }: { files: ProjectKnowledge['files']; allowed: number }) {
  return (
    <KnowledgeBlock title={`Arquivos que entram (${files.length < allowed ? `${files.length} de ` : ''}${allowed})`}>
      {files.length === 0 ? (
        <p className={styles.meta}>Nenhum arquivo listado ainda.</p>
      ) : (
        <ul className={styles.plainList} aria-label="Arquivos que entram">
          {files.map((file) => (
            <li key={file.path}>
              <span className={styles.mono}>{file.path}</span>{' '}
              <span className={file.state === 'outdated' || file.state === 'pending' ? styles.warning : styles.meta}>
                ({FILE_STATE_LABEL[file.state]})
              </span>
            </li>
          ))}
        </ul>
      )}
    </KnowledgeBlock>
  );
}

function StructureMap({ value }: { value: KnowledgeMap }) {
  if (value.state !== 'read') {
    return (
      <KnowledgeBlock>
        <p className={styles.meta}>
          {value.state === 'unavailable'
            ? 'A inteligência local não está ligada, então o mapa não foi consultado. Ele aparece depois de "Atualizar agora".'
            : 'O projeto ainda não tem índice, então não há mapa. "Atualizar agora" monta o índice e o mapa.'}
        </p>
      </KnowledgeBlock>
    );
  }
  const relations = value.relations.imports + value.relations.uses + value.relations.tests;
  const { history } = value;
  return (
    <KnowledgeBlock>
      <ul className={styles.metrics} aria-label="Resumo do mapa">
        <MetricCard
          label="Relações entre arquivos"
          value={relations}
          hint={`${value.relations.imports} importam · ${value.relations.uses} usam · ${value.relations.tests} testes`}
        />
        <MetricCard
          label="Commits lidos"
          value={history.commits}
          hint={history.head === null ? 'Histórico ainda não lido' : `Até o commit ${history.head}`}
        />
        <MetricCard
          label="Versões (tags)"
          value={value.releases}
          hint={value.releases === 0 ? 'Nenhuma tag no git' : 'Cada uma liga aos commits que traz'}
        />
        <MetricCard
          label="Âncoras do Spock"
          value={value.runs + value.reviews}
          hint={`${count(value.runs, 'execução', 'execuções')} · ${count(value.reviews, 'revisão', 'revisões')}`}
        />
      </ul>
      <p className={styles.meta}>
        {history.readAt === null
          ? 'O histórico do git ainda não foi lido por esta máquina.'
          : `Última leitura do histórico: ${formatEngineDate(history.readAt)}.`}{' '}
        {count(history.touches, 'arquivo tocado', 'arquivos tocados')} nos commits ·{' '}
        {count(value.links.changes, 'arquivo ligado a pull request', 'arquivos ligados a pull requests')} ·{' '}
        {count(value.links.violates, 'arquivo com violação de arquitetura', 'arquivos com violação de arquitetura')}.
      </p>
      {value.unmapped.length > 0 ? (
        <p className={styles.warning}>
          O mapa não liga arquivos de {value.unmapped.map((item) => `${item.language} (${item.files})`).join(', ')}:
          para eles não há quem usa quem. Os arquivos continuam no índice e na busca.
        </p>
      ) : null}
      {value.dependentsCut > 0 ? (
        <p className={styles.warning}>
          {count(value.dependentsCut, 'arquivo é usado', 'arquivos são usados')} por mais de {value.dependentsLimit}{' '}
          outros: o índice mostra só os primeiros {value.dependentsLimit} dependentes de cada um.
        </p>
      ) : null}
    </KnowledgeBlock>
  );
}

/**
 * Sincronizar não autoriza alimentar o conhecimento: a decisão é de cada vínculo, na central de integrações.
 */
function ExternalSources({ sources }: { sources: KnowledgeExternalSource[] }) {
  return (
    <KnowledgeBlock>
      {sources.length === 0 ? (
        <p className={styles.meta}>
          Nenhuma ferramenta vinculada a este projeto. Itens do GitHub ou do Jira só entram aqui se você vincular a
          ferramenta em <Link to={pathTo('integrations')}>Conexões › Serviços</Link> e autorizar.
        </p>
      ) : (
        <>
          <ul className={styles.rows} aria-label="Fontes externas">
            {sources.map((source) => (
              <li key={source.integrationId} className={styles.row}>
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
                <StatusChip tone={source.authorized ? 'success' : 'neutral'}>
                  {source.authorized ? 'Autorizada como contexto' : 'Não autorizada'}
                </StatusChip>
              </li>
            ))}
          </ul>
          <div className={styles.rowActions}>
            <DetailsDrawer
              trigger="O que passa a ser enviado quando uma fonte é autorizada"
              title="Fontes externas autorizadas"
              description="O que entra no índice e o que nunca vai ao provedor."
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
  return (
    <KnowledgeBlock>
      {memory.documents === 0 ? (
        <p className={styles.meta}>
          Nenhuma decisão registrada neste projeto. As decisões que você registrar em{' '}
          <Link to={pathTo('management')}>Andamento</Link> passam a servir de memória para os agentes.
        </p>
      ) : (
        <p className={styles.meta}>
          {count(memory.documents, 'decisão', 'decisões')} no índice ·{' '}
          {[
            count(memory.indexed, 'indexada', 'indexadas'),
            count(memory.outdated, 'mudou desde a indexação', 'mudaram desde a indexação'),
            count(memory.pending, 'ainda não indexada', 'ainda não indexadas')
          ].join(', ')}
          .
        </p>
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

function MetricCard({ label, value, hint }: { label: string; value: string | number; hint: string }) {
  return (
    <li>
      <SurfaceCard className={styles.metricCard}>
        <p className={styles.metricLabel}>{label}</p>
        <p className={styles.metricValue}>{value}</p>
        <p className={styles.metricHint}>{hint}</p>
      </SurfaceCard>
    </li>
  );
}

function progressText(progress: RefreshProgress): string {
  if (progress.stage === 'reading') return 'Atualizando o índice em segundo plano: lendo os arquivos do projeto…';
  const indexed = Math.max(0, progress.sources - progress.pending);
  return `Atualizando o índice em segundo plano: ${indexed.toLocaleString('pt-BR')} de ${large(progress.sources, 'fonte', 'fontes')} no índice.`;
}
