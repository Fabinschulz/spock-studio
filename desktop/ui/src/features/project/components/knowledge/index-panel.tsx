import { AppIcon, InlineNotice, PageSection, RefreshButton, ResourceView } from '@/shared/components';
import type { ProjectKnowledge } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import type { ReactNode } from 'react';

import { large } from '../../domain/knowledge-text';
import type { KnowledgeIndex } from '../../hooks/use-knowledge-index';
import type { RefreshProgress } from '../../hooks/use-refresh-progress';
import styles from '../../project-page.module.scss';

export interface IndexPanelProps {
  index: KnowledgeIndex;
  title: string;
  description: string;
  /** Leituras que só esta área faz além do índice: "Ler de novo" refaz também elas. */
  onReload?: () => void;
  children: (knowledge: ProjectKnowledge) => ReactNode;
}

/**
 * O que as áreas do índice têm em comum: o título, o "Ler de novo" e o "Atualizar agora", o resultado da última ação, o
 * andamento da atualização em segundo plano e a leitura do conhecimento. Só caminhos e tamanhos: o conteúdo dos arquivos
 * não sai do motor.
 */
export function IndexPanel({ index, title, description, onReload, children }: IndexPanelProps) {
  const { knowledge, action, progress, refreshing, reload, refresh } = index;
  return (
    <PageSection
      title={title}
      description={description}
      action={
        knowledge.status !== 'loading' ? (
          <span className={styles.rowActions}>
            <RefreshButton
              label="Ler de novo"
              disabled={action.busy}
              onClick={() => {
                reload();
                onReload?.();
              }}
            />
            <Button
              type="button"
              variant="contained"
              size="small"
              startIcon={<AppIcon name="refresh" size="sm" />}
              disabled={refreshing}
              onClick={refresh}
            >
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

function progressText(progress: RefreshProgress): string {
  if (progress.stage === 'reading') return 'Atualizando o índice em segundo plano: lendo os arquivos do projeto…';
  const indexed = Math.max(0, progress.sources - progress.pending);
  return `Atualizando o índice em segundo plano: ${indexed.toLocaleString('pt-BR')} de ${large(progress.sources, 'fonte', 'fontes')} no índice.`;
}
