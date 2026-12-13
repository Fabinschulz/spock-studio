import { CollapsibleSection, MetricGrid, MetricItem, PathList, StatusChip } from '@/shared/components';
import type { ProjectKnowledge } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';

import {
  count,
  FILE_STATE_LABEL,
  indexSummary,
  INDEX_STATE_TEXT,
  knowledgeProblems,
  lastRefreshText
} from '../domain/knowledge-text';
import styles from './knowledge-files-overview.module.scss';

/**
 * A situação do índice em uma olhada: quatro números e o que merece atenção. Caminhos, regras e o texto do último
 * resultado ficam em seções recolhidas, para quem vai investigar.
 */
export function FilesOverview({ knowledge }: { knowledge: ProjectKnowledge }) {
  const problems = knowledgeProblems(knowledge);
  const authorized = knowledge.external.filter((source) => source.authorized).length;
  const last = knowledge.lastRefresh ?? null;
  const ignored = knowledge.excluded.reduce((total, group) => total + group.count, 0);

  return (
    <>
      <MetricGrid aria-label="Resumo do conhecimento" density="compact">
        <MetricItem
          label="Arquivos indexados"
          value={knowledge.indexState === 'read' ? knowledge.indexed.toLocaleString('pt-BR') : 'Sem dados'}
          hint={`de ${knowledge.allowed.toLocaleString('pt-BR')} permitidos`}
        />
        <MetricItem
          label="Última atualização"
          value={last ? formatEngineDate(last.refreshedAt) : 'Nunca'}
          hint={last ? count(last.documents, 'documento', 'documentos') : 'Índice ainda não montado'}
        />
        <MetricItem
          label="Fontes externas"
          value={knowledge.external.length}
          hint={knowledge.external.length === 0 ? 'Nenhuma vinculada' : `${authorized} autorizada(s)`}
        />
        <MetricItem
          label="Avisos"
          value={problems.length}
          tone={problems.length > 0 ? 'warning' : 'neutral'}
          hint={problems.length === 0 ? 'Tudo em dia' : 'Detalhes abaixo'}
        />
      </MetricGrid>

      {knowledge.indexState === 'read' && problems.length === 0 ? (
        <StatusChip tone="success">Nenhum problema no índice</StatusChip>
      ) : null}

      <div className={styles.sections}>
        {problems.length > 0 ? (
          <CollapsibleSection
            title="Problemas identificados"
            count={problems.length}
            countLabel={count(problems.length, 'problema', 'problemas')}
            tone="warning"
            defaultOpen
          >
            <ul className={styles.problems}>
              {problems.map((problem) => (
                <li key={problem.id} className={styles.problem}>
                  <p>{problem.text}</p>
                  {problem.files.length > 0 ? (
                    <PathList
                      aria-label={`Arquivos: ${problem.text}`}
                      items={problem.files}
                      total={problem.total}
                      initialCount={5}
                    />
                  ) : null}
                </li>
              ))}
            </ul>
          </CollapsibleSection>
        ) : null}

        <CollapsibleSection title="Resumo do índice">
          <p>
            {knowledge.allowed === 1
              ? '1 arquivo pode alimentar o contexto dos agentes.'
              : `${knowledge.allowed} arquivos podem alimentar o contexto dos agentes.`}{' '}
            {knowledge.indexState === 'read' ? indexSummary(knowledge) : INDEX_STATE_TEXT[knowledge.indexState]}
          </p>
          <p className={knowledge.lastRefresh && knowledge.lastRefresh.pending > 0 ? styles.warning : undefined}>
            {lastRefreshText(last)}
          </p>
        </CollapsibleSection>

        <CollapsibleSection
          title="Arquivos ignorados"
          count={ignored}
          countLabel={count(ignored, 'arquivo ignorado', 'arquivos ignorados')}
        >
          {knowledge.excluded.length === 0 ? (
            <p className={styles.muted}>Nenhum arquivo ficou de fora.</p>
          ) : (
            <ul className={styles.groups} aria-label="Arquivos fora do conhecimento">
              {knowledge.excluded.map((group) => (
                <li key={group.reason} className={styles.group}>
                  <span className={styles.groupHead}>
                    <span className={styles.groupLabel}>{group.label}</span>
                    <span className={styles.muted}>{group.count}</span>
                  </span>
                  <code className={styles.examples}>
                    {group.examples.join(', ')}
                    {group.count > group.examples.length ? ', …' : ''}
                  </code>
                </li>
              ))}
            </ul>
          )}
        </CollapsibleSection>

        <CollapsibleSection
          title="Arquivos que entram"
          count={knowledge.allowed}
          countLabel={count(knowledge.allowed, 'arquivo', 'arquivos')}
        >
          {knowledge.files.length === 0 ? (
            <p className={styles.muted}>Nenhum arquivo listado ainda.</p>
          ) : (
            <PathList
              aria-label="Arquivos que entram"
              total={knowledge.allowed}
              items={knowledge.files.map((file) => ({
                path: file.path,
                note: FILE_STATE_LABEL[file.state],
                tone: file.state === 'outdated' || file.state === 'pending' ? 'warning' : 'neutral'
              }))}
            />
          )}
        </CollapsibleSection>

        <CollapsibleSection title="Regras do projeto">
          {knowledge.include.length === 0 && knowledge.exclude.length === 0 ? (
            <p className={styles.muted}>
              Nenhuma regra declarada: entra todo arquivo permitido pelas proteções do Spock.
            </p>
          ) : (
            <dl className={styles.rules}>
              {knowledge.include.length > 0 ? (
                <>
                  <dt>Só entram</dt>
                  <dd>{knowledge.include.join(', ')}</dd>
                </>
              ) : null}
              {knowledge.exclude.length > 0 ? (
                <>
                  <dt>Nunca entram</dt>
                  <dd>{knowledge.exclude.join(', ')}</dd>
                </>
              ) : null}
            </dl>
          )}
        </CollapsibleSection>
      </div>
    </>
  );
}
