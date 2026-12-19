import { AttentionList, PageSection, type AttentionItem } from '@/shared/components';
import { Button } from '@mariliz/ui-kit';

import { MAX_ATTENTION, type AttentionFact } from '../../domain/attention';
import type { ProjectTab } from '../../domain/project-tabs';
import styles from './attention-panel.module.scss';

interface AttentionPanelProps {
  facts: readonly AttentionFact[];
  /** Ainda falta ler algo que pode gerar um ponto (versões, modelo de IA): "nada" seria cedo demais. */
  pending: boolean;
  onOpenTab: (tab: ProjectTab) => void;
}

function toItem(fact: AttentionFact, onOpenTab: (tab: ProjectTab) => void): AttentionItem {
  const { target } = fact;
  return {
    id: fact.id,
    tone: fact.tone,
    text: (
      <>
        {fact.text}
        <span className={styles.origin}>Origem: {fact.origin}.</span>
      </>
    ),
    action: !target ? undefined : target.kind === 'tab' ? (
      <Button type="button" variant="text" onClick={() => onOpenTab(target.tab)}>
        {target.label}
      </Button>
    ) : (
      <Button type="button" variant="text" href={target.to}>
        {target.label}
      </Button>
    )
  };
}

/** No máximo cinco pontos, do mais grave ao menos grave, cada um com a origem do dado: nada aqui é nota nem estimativa. */
export function AttentionPanel({ facts, pending, onOpenTab }: AttentionPanelProps) {
  const shown = facts.slice(0, MAX_ATTENTION);
  const hidden = facts.length - shown.length;

  return (
    <PageSection
      variant="panel"
      title="Pontos de atenção"
      description="Fatos lidos do projeto, cada um com a origem para você conferir."
    >
      <AttentionList
        title="Do mais grave ao menos grave"
        items={shown.map((fact) => toItem(fact, onOpenTab))}
        emptyText={pending ? 'Conferindo versões e modelo de IA…' : 'Nada pede atenção'}
      />
      {hidden > 0 ? (
        <p className={styles.more}>
          Mais {hidden} {hidden === 1 ? 'ponto' : 'pontos'} fora desta lista.
        </p>
      ) : null}
    </PageSection>
  );
}
