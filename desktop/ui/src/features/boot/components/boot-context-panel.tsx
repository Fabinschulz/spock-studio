import { BootObservabilitySummary, ContextSelectionSummary } from '@/features/context';
import { SurfaceCard } from '@/shared/components';
import type { BootResult, TaskBrief } from '@/shared/schema';

import styles from './boot-context-panel.module.scss';

interface BootContextPanelProps {
  result: BootResult;
  brief?: TaskBrief | null;
}

/**
 * Painel ao lado do resultado no Centro: fontes, tools, modelo e juízes já no BootResult.
 * Sem chamada extra e sem inventar veredito; campo ausente permanece "sem dado".
 */
export function BootContextPanel({ result, brief = null }: BootContextPanelProps) {
  const hasSelection = (result.selection?.length ?? 0) > 0;
  const hasObservability =
    result.toolsConsulted !== undefined || result.model !== undefined || result.judges !== undefined;
  const evidence = brief?.context.evidence ?? [];
  const hasEvidence = evidence.length > 0;

  if (!hasSelection && !hasObservability && !hasEvidence) return null;

  return (
    <SurfaceCard as="section" className={styles.panel} aria-label="Contexto deste preparo">
      <header className={styles.header}>
        <h2 className={styles.title}>Contexto do preparo</h2>
        <p className={styles.lead}>
          O que o Spock usou neste Boot. Sem revisão quality.review_*, juízes ficam sem dado.
        </p>
      </header>

      {hasEvidence ? (
        <section className={styles.section} aria-label="Evidencias do brief">
          <p className={styles.sectionTitle}>Evidencias do indice</p>
          <ul className={styles.evidence}>
            {evidence.map((item) => (
              <li key={`${item.path}:${item.startLine}`}>
                <code className={styles.path}>{item.path}</code>
                <span className={styles.meta}>
                  L{item.startLine}
                  {item.heading ? ` · ${item.heading}` : ''}
                </span>
              </li>
            ))}
          </ul>
        </section>
      ) : null}

      {hasSelection ? <ContextSelectionSummary selection={result.selection ?? []} label="Fontes de contexto" /> : null}

      {hasObservability ? (
        <BootObservabilitySummary toolsConsulted={result.toolsConsulted} model={result.model} judges={result.judges} />
      ) : null}
    </SurfaceCard>
  );
}
