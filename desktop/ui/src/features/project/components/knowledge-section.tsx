import type { EngineClient } from '@/shared/api';
import { useAction, useAsyncResource, type Resource } from '@/shared/hooks';
import { pathTo } from '@/shared/routing';
import type {
  KnowledgeExternalSource,
  KnowledgeMap,
  KnowledgeMemory,
  KnowledgeRefresh,
  ProjectKnowledge
} from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useCallback, type ReactNode } from 'react';
import { Link } from 'react-router';

import {
  DetailsDrawer,
  Disclosure,
  InlineNotice,
  PageSection,
  ResourceView,
  StatusChip,
  SurfaceCard
} from '@/shared/components';
import { useRefreshProgress, type RefreshProgress } from '../hooks/use-refresh-progress';
import styles from '../project-page.module.scss';
import { readKnowledge, readKnowledgeMap, refreshKnowledge } from '../service/project-api';

const FILE_STATE_LABEL: Record<ProjectKnowledge['files'][number]['state'], string> = {
  indexed: 'indexado',
  outdated: 'mudou desde a indexação',
  pending: 'ainda não indexado',
  unknown: 'estado do índice não lido'
};

const INDEX_STATE_TEXT: Record<Exclude<ProjectKnowledge['indexState'], 'read'>, string> = {
  runtimeStopped:
    'A inteligência local não está ligada, então o índice não foi consultado. Ela liga em "Atualizar agora" ou na próxima execução de um pedido de engenharia.',
  runtimeUnavailable: 'A inteligência local não está disponível nesta instalação; não há índice para consultar.',
  failed: 'A inteligência local não respondeu à consulta do índice. Tente ler de novo.'
};

/** Só caminhos e tamanhos: o conteúdo dos arquivos não sai do motor. */
export function KnowledgeSection({ client, projectId }: { client: EngineClient; projectId: string }) {
  const knowledge = useAsyncResource(
    useCallback(() => readKnowledge(client, projectId), [client, projectId]),
    { keepPrevious: true }
  );
  // O mapa é um acréscimo: se a leitura dele falha, a tela segue sem o bloco.
  const map = useAsyncResource(
    useCallback(() => readKnowledgeMap(client, projectId), [client, projectId]),
    { keepPrevious: true }
  );
  const { reload: reloadKnowledge } = knowledge;
  const { reload: reloadMap } = map;
  const reload = useCallback(() => {
    reloadKnowledge();
    reloadMap();
  }, [reloadKnowledge, reloadMap]);
  const action = useAction(reload);
  const { progress, follow } = useRefreshProgress(client, projectId, reload);
  const refreshing = action.busy || progress !== null;
  const refresh = () =>
    void action.run(
      async () => {
        const result = await refreshKnowledge(client, projectId);
        if (result.outcome === 'running') follow();
        return result;
      },
      'Não foi possível atualizar o índice do projeto.',
      { success: refreshNotice }
    );

  return (
    <PageSection
      title="Conhecimento do projeto"
      description="O que os agentes podem ler. Listas ficam abertas; o detalhe de política abre no painel."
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
        {(value) => <KnowledgeContent knowledge={value} map={map} />}
      </ResourceView>
    </PageSection>
  );
}

function KnowledgeContent({ knowledge, map }: { knowledge: ProjectKnowledge; map: Resource<KnowledgeMap> }) {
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

      <StructureMap map={map} />

      <ExternalSources sources={knowledge.external} />

      <DecisionMemorySection memory={knowledge.memory} />

      <Disclosure summary="Detalhe dos arquivos: regras, o que ficou de fora e o que entra">
        <div className={styles.blocks}>
          <DeclaredRules include={knowledge.include} exclude={knowledge.exclude} />
          <ExcludedFiles groups={knowledge.excluded} />
          <IncludedFiles files={knowledge.files} allowed={knowledge.allowed} />
        </div>
      </Disclosure>
    </>
  );
}

/** O título e o que ele introduz andam juntos; o espaço entre blocos é da seção, não do título. */
function KnowledgeBlock({ title, children }: { title: ReactNode; children: ReactNode }) {
  return (
    <div className={styles.block}>
      <h3 className={styles.blockTitle}>{title}</h3>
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

/** Só contagens: o que liga arquivo a arquivo vive no índice e chega à IDE pela busca, não passa por esta tela. */
function StructureMap({ map }: { map: Resource<KnowledgeMap> }) {
  if (map.status !== 'ready') return null;
  const value = map.value;
  if (value.state !== 'read') {
    return (
      <KnowledgeBlock title="Mapa do projeto">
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
    <KnowledgeBlock title="Mapa do projeto (quem usa quem)">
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
    <KnowledgeBlock title="Fontes externas (itens sincronizados)">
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
function DecisionMemorySection({ memory }: { memory: KnowledgeMemory }) {
  return (
    <KnowledgeBlock title="Decisões registradas (memória do projeto)">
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

function externalDetail(source: KnowledgeExternalSource): string {
  if (!source.authorized) {
    return `${count(source.items, 'item sincronizado', 'itens sincronizados')}, nenhum entra no índice nem vai ao provedor de IA. A decisão é do vínculo, em Integrações.`;
  }
  const parts = [
    `${source.documents} de ${count(source.items, 'item', 'itens')} entram no índice`,
    count(source.indexed, 'indexado', 'indexados'),
    count(source.outdated, 'mudou desde a indexação', 'mudaram desde a indexação'),
    count(source.pending, 'ainda não indexado', 'ainda não indexados')
  ];
  if (source.withheld > 0) {
    parts.push(
      `${count(source.withheld, 'ficou de fora', 'ficaram de fora')} (acima do limite ou com possível segredo no texto)`
    );
  }
  return `${parts.join(', ')}.`;
}

function count(value: number, one: string, many: string): string {
  return `${value} ${value === 1 ? one : many}`;
}

/** O que a pessoa vê depois de pedir a atualização: o resultado, não só "deu certo". */
function refreshNotice(result: KnowledgeRefresh): string {
  if (result.outcome === 'running') {
    return `A atualização do índice continua em segundo plano: ${large(result.updated, 'documento gravado', 'documentos gravados')} até agora e ${large(result.pending, 'fonte ainda por entrar', 'fontes ainda por entrar')}. O andamento aparece nesta tela.`;
  }
  if (result.outcome === 'upToDate')
    return `O índice já estava em dia: ${count(result.documents, 'documento', 'documentos')}.`;
  const changes = `${count(result.updated, 'documento gravado', 'documentos gravados')}, ${count(result.removed, 'removido', 'removidos')}`;
  return result.outcome === 'partial'
    ? `Índice atualizado em parte (${changes}): ${count(result.pending, 'fonte mudada ficou', 'fontes mudadas ficaram')} de fora. Atualize de novo; se continuar, o índice recusou o documento.`
    : `Índice atualizado: ${changes}.`;
}

function lastRefreshText(last: KnowledgeRefresh | null): string {
  if (last === null) {
    return 'O índice deste projeto ainda não foi montado nesta máquina. Ele é conferido quando o projeto é aberto; "Atualizar agora" faz na hora.';
  }
  const size = `${count(last.documents, 'documento', 'documentos')} em ${count(last.chunks, 'trecho', 'trechos')}`;
  const parts = [
    last.outcome === 'running'
      ? `A atualização do índice está em andamento. Até agora: ${size}.`
      : `Última conferência do índice: ${formatEngineDate(last.refreshedAt)}. ${size}.`
  ];
  if (last.pending > 0) {
    parts.push(`${count(last.pending, 'fonte mudada ainda está', 'fontes mudadas ainda estão')} fora do índice.`);
  }
  if (last.truncated > 0) {
    parts.push(
      `${count(last.truncated, 'documento perdeu', 'documentos perderam')} o fim por passar do teto de trechos por arquivo.`
    );
  }
  return parts.join(' ');
}

function progressText(progress: RefreshProgress): string {
  if (progress.stage === 'reading') return 'Atualizando o índice em segundo plano: lendo os arquivos do projeto…';
  const indexed = Math.max(0, progress.sources - progress.pending);
  return `Atualizando o índice em segundo plano: ${indexed.toLocaleString('pt-BR')} de ${large(progress.sources, 'fonte', 'fontes')} no índice.`;
}

/** Projeto grande passa do milhar: o número vai com o separador. */
function large(value: number, one: string, many: string): string {
  return `${value.toLocaleString('pt-BR')} ${value === 1 ? one : many}`;
}

function cutText(cut: ProjectKnowledge['cut']): string {
  const limit = cut.maxChars.toLocaleString('pt-BR');
  const rest = cut.count - cut.examples.length;
  const listed = cut.examples.length === 0 ? '.' : `: ${cut.examples.join(', ')}${rest > 0 ? ` e mais ${rest}` : ''}.`;
  return cut.count === 1
    ? `1 arquivo passa de ${limit} caracteres e só o começo dele está na busca${listed}`
    : `${cut.count} arquivos passam de ${limit} caracteres e só o começo deles está na busca${listed}`;
}

function indexSummary(knowledge: ProjectKnowledge): string {
  const parts = [
    count(knowledge.indexed, 'indexado', 'indexados'),
    count(knowledge.outdated, 'mudou desde a indexação', 'mudaram desde a indexação'),
    count(knowledge.pending, 'ainda não indexado', 'ainda não indexados')
  ];
  if (knowledge.orphaned > 0) {
    parts.push(
      count(knowledge.orphaned, 'no índice sem arquivo correspondente', 'no índice sem arquivo correspondente')
    );
  }
  return `No índice: ${parts.join(', ')}.`;
}
