import { Disclosure, StatusChip } from '@/shared/components';
import type { CodeStructureView, InterfaceAnalysis } from '@/shared/schema';
import { Alert } from '@mariliz/ui-kit';
import { useId } from 'react';

import styles from './stage.module.scss';

const KIND: Record<string, string> = {
  spa: 'SPA autenticada (painel)',
  site: 'Site de várias páginas',
  hybrid: 'Híbrido (área pública e painel)'
};

const NAVIGATION: Record<string, string> = { sidebar: 'Menu lateral', 'top-bar': 'Barra superior' };

const PATTERN: Record<string, string> = {
  modal: 'janela (modal)',
  drawer: 'gaveta lateral',
  page: 'página própria',
  card: 'no cartão da tela'
};

const LIST: Record<string, string> = { table: 'tabela', cards: 'cartões', none: 'sem lista' };

const FILTER: Record<string, string> = {
  inline: 'formulário de filtros acima da lista',
  drawer: 'busca e gaveta de mais filtros'
};

const CODE_STYLE: Record<string, string> = {
  'feature-folders': 'Pastas por feature (service, tela e shared)',
  'by-type': 'Pastas por tipo de arquivo'
};

const FRAMEWORK: Record<string, string> = { react: 'React (Vite)', next: 'Next.js (App Router)', vue: 'Vue' };

const ORIGIN: Record<string, string> = {
  recommended: 'Recomendado pelo Spock',
  declared: 'Decidido no desenho, diferente da recomendação'
};

/**
 * O formato da interface que o Spock decidiu sozinho a partir do escopo: o tipo do projeto, a navegação e o padrão de cada recurso, cada decisão com o
 * motivo, mais as perguntas que ele não conseguiu responder. É só para conferir antes de aprovar; a decisão sai do motor, não desta tela.
 */
export function InterfaceFormat({
  analysis,
  compact = false,
  level = 4
}: {
  analysis: InterfaceAnalysis;
  compact?: boolean;
  level?: 3 | 4;
}) {
  const titleId = useId();
  const Heading = level === 3 ? 'h3' : 'h4';
  const SubHeading = level === 3 ? 'h4' : 'h5';
  const { navigation, signals } = analysis;
  const navigationLabel = NAVIGATION[navigation.kind] ?? navigation.kind;
  const traits = [
    navigation.collapsible ? 'recolhível' : null,
    navigation.grouped ? 'agrupado por área' : null,
    navigation.breadcrumb ? 'com breadcrumb' : null
  ].filter((item): item is string => item !== null);

  return (
    <section className={styles.block} aria-labelledby={titleId}>
      <div className={styles.blockHead}>
        <Heading id={titleId} className={styles.blockTitle}>
          {compact ? 'Formato da interface (resumo)' : 'Formato da interface'}
        </Heading>
        <span className={styles.hint}>{ORIGIN[analysis.origin] ?? analysis.origin}</span>
      </div>

      <div className={styles.tags}>
        <StatusChip tone="info">{KIND[analysis.kind] ?? analysis.kind}</StatusChip>
        <StatusChip tone="neutral">{[navigationLabel, ...traits].join(', ')}</StatusChip>
        <StatusChip tone="neutral">
          {signals.resources} {signals.resources === 1 ? 'recurso' : 'recursos'}, {signals.crudResources} com cadastro
          completo
        </StatusChip>
        <StatusChip tone={signals.contractRead ? 'success' : 'warning'}>
          {signals.contractRead ? 'Contrato da API lido' : 'Sem contrato da API: campos estimados'}
        </StatusChip>
      </div>

      <ul className={styles.bullets} aria-label="Justificativa do formato">
        <li>{analysis.kindReason}</li>
        <li>{navigation.reason}</li>
      </ul>

      {compact || analysis.resources.length === 0 ? null : (
        <ul className={styles.items} aria-label="Padrão por recurso">
          {analysis.resources.map((resource) => (
            <li key={resource.route || resource.name} className={styles.item}>
              <div className={styles.itemHead}>
                <strong className={styles.itemTitle}>{resource.label ?? resource.name}</strong>{' '}
                <span className={styles.id}>{resource.route}</span>
                {resource.assumed ? <span className={styles.hint}> (campos estimados)</span> : null}
              </div>
              <p className={styles.itemText}>{resourceSummary(resource)}</p>
              <Disclosure summary="Por que este padrão">
                <p className={styles.itemText}>{resource.reason}</p>
              </Disclosure>
            </li>
          ))}
        </ul>
      )}

      {analysis.codeStructure ? (
        <CodeStructureBlock structure={analysis.codeStructure} compact={compact} level={level} />
      ) : null}

      {analysis.divergences.length > 0 ? (
        <>
          <SubHeading className={styles.blockTitle}>Decisões diferentes da recomendação</SubHeading>
          <ul className={styles.bullets}>
            {analysis.divergences.map((item) => (
              <li key={item}>{item}</li>
            ))}
          </ul>
        </>
      ) : null}

      {analysis.questions.length > 0 ? (
        <Alert
          severity="info"
          title={`${analysis.questions.length} ${analysis.questions.length === 1 ? 'pergunta' : 'perguntas'} em aberto sobre o formato`}
          description={
            <ul className={styles.bullets}>
              {analysis.questions.map((question) => (
                <li key={question.id}>
                  {question.text}{' '}
                  <span className={styles.hint}>Por enquanto o Spock assumiu: {question.assumption}</span>
                </li>
              ))}
            </ul>
          }
        />
      ) : null}

      {compact ? null : (
        <p className={styles.hint}>
          Para decidir diferente, peça ao agente para registrar <code>interfaceLayout</code> com o motivo na arquitetura
          (ou escreva <code>layout.declared</code> em <code>.spock/arquitetura/interface.json</code>): a recomendação
          não é trocada sem o motivo.
        </p>
      )}
    </section>
  );
}

/** A estrutura de pastas do código: o estilo, o que vai em cada pasta e onde cada tela mora, para conferir antes de aprovar. */
function CodeStructureBlock({
  structure,
  compact,
  level
}: {
  structure: CodeStructureView;
  compact: boolean;
  level: 3 | 4;
}) {
  const SubHeading = level === 3 ? 'h4' : 'h5';
  const byFeature = structure.style === 'feature-folders';
  return (
    <>
      <SubHeading className={styles.blockTitle}>Estrutura de pastas do código</SubHeading>
      <div className={styles.tags}>
        <StatusChip tone="info">{CODE_STYLE[structure.style] ?? structure.style}</StatusChip>
        <StatusChip tone="neutral">{FRAMEWORK[structure.framework] ?? structure.framework}</StatusChip>
        {byFeature ? (
          <StatusChip tone="neutral">
            {structure.features.length} {structure.features.length === 1 ? 'domínio' : 'domínios'}, service em cada um
          </StatusChip>
        ) : null}
      </div>
      <p className={styles.itemText}>{structure.reason}</p>
      {compact || !byFeature || structure.features.length === 0 ? null : (
        <ul className={styles.items} aria-label="Pastas por domínio">
          {structure.features.map((feature) => (
            <li key={feature.path} className={styles.item}>
              <div className={styles.itemHead}>
                <strong className={styles.itemTitle}>{feature.domain}</strong>{' '}
                <span className={styles.id}>{feature.path}</span>
              </div>
              <p className={styles.itemText}>
                Telas: {feature.screens.map((screen) => `${screen.resource} (${screen.path})`).join(', ')}. Service em{' '}
                {feature.servicePath}.
              </p>
            </li>
          ))}
        </ul>
      )}
      {compact || !byFeature ? null : (
        <p className={styles.hint}>
          O service tem um arquivo por responsabilidade ({structure.serviceFiles.join(', ')}); só sobe para{' '}
          <code>shared</code> ({structure.sharedFolders.join(', ')}) o que duas ou mais features usam, e o teste{' '}
          <code>{structure.architectureTest}</code> confere as regras.
        </p>
      )}
    </>
  );
}

function resourceSummary(resource: InterfaceAnalysis['resources'][number]): string {
  const parts: string[] = [];
  if (resource.list !== 'none') {
    const filter = FILTER[resource.filterForm];
    parts.push(
      `Lista em ${LIST[resource.list] ?? resource.list}${filter ? ` com ${filter}` : ''}${resource.paginated ? ', paginada no servidor' : ''}${resource.filtersInUrl ? ', com filtros e página na URL' : ''}`
    );
  }
  if (resource.create) parts.push(`criar em ${PATTERN[resource.create] ?? resource.create}`);
  if (resource.edit && resource.edit !== resource.create)
    parts.push(`editar em ${PATTERN[resource.edit] ?? resource.edit}`);
  if (resource.detail) parts.push(`detalhe em ${PATTERN[resource.detail] ?? resource.detail}`);
  if (resource.confirmDelete) parts.push('apagar com confirmação em janela');
  if (resource.actions > 0)
    parts.push(
      `${resource.actions} ação(ões) em botão${resource.confirmActions > 0 ? `, ${resource.confirmActions} com confirmação em janela antes de rodar` : ''}`
    );
  if (resource.workspace) parts.push('sem lista: página do item com seções e as ações');
  const text = parts.join('; ');
  return text.charAt(0).toUpperCase() + text.slice(1) + '.';
}
