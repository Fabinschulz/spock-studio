import { StatusChip } from '@/shared/components';
import { formatEngineDate } from '@/shared/utils';

import type { BrainHarness } from '../../domain/brain/brain-model';
import { HARNESS_STATE } from '../../domain/harness-state';
import { count } from '../../domain/knowledge-text';
import styles from './brain.module.scss';

const MODE_NOTE: Record<string, string> = {
  block: 'só o bloco do Spock',
  merge: 'só as chaves do Spock'
};

function Section({ title, items }: { title: string; items: readonly string[] }) {
  if (items.length === 0) return null;
  return (
    <div className={styles.section}>
      <h4 className={styles.sectionTitle}>{title}</h4>
      <ul className={styles.list}>
        {items.map((item) => (
          <li key={item}>{item}</li>
        ))}
      </ul>
    </div>
  );
}

/**
 * O que o lock e o catálogo dizem de um componente do Harness: a ficha escrita pelo produto, o estado de cada arquivo contra o que
 * foi aplicado e as revisões que mexeram nele. Nada daqui é conteúdo de arquivo do projeto.
 */
export function BrainHarnessDetails({ harness }: { harness: BrainHarness }) {
  const { sheet, files, referenceChanges, revisions } = harness;
  return (
    <>
      {sheet ? (
        <div className={styles.section}>
          <h4 className={styles.sectionTitle}>Quando age</h4>
          <p className={styles.text}>{sheet.whenItActs}</p>
        </div>
      ) : null}
      {sheet ? <Section title="O que lê" items={sheet.reads} /> : null}
      {sheet ? <Section title="O que pode mudar" items={sheet.canChange} /> : null}
      {sheet ? (
        <Section title="Ferramentas do agente" items={sheet.tools.map((tool) => `${tool.name}: ${tool.plain}`)} />
      ) : null}

      <div className={styles.section}>
        <h4 className={styles.sectionTitle}>Arquivos que ele escreveu</h4>
        <ul className={styles.list}>
          {files.map((file) => {
            const state = HARNESS_STATE[file.state];
            return (
              <li key={file.path}>
                <span className={styles.mono}>{file.path}</span>
                {MODE_NOTE[file.mode] ? <span className={styles.muted}> ({MODE_NOTE[file.mode]})</span> : null}{' '}
                <StatusChip tone={state.tone}>{state.label}</StatusChip>
              </li>
            );
          })}
        </ul>
      </div>

      {referenceChanges.length > 0 ? (
        <Section title="O que o catálogo deste motor mudou" items={referenceChanges} />
      ) : null}

      <div className={styles.section}>
        <h4 className={styles.sectionTitle}>Revisões do Harness</h4>
        <p className={styles.text}>
          {revisions.count === 0
            ? 'Nenhuma revisão registrada mexeu neste componente.'
            : `${count(revisions.count, 'revisão mexeu', 'revisões mexeram')} neste componente${
                revisions.lastAt ? `; a última em ${formatEngineDate(revisions.lastAt)}` : ''
              }.`}
        </p>
      </div>

      {sheet ? (
        <div className={styles.section}>
          <h4 className={styles.sectionTitle}>De onde vem</h4>
          <p className={styles.text}>{sheet.origin}</p>
        </div>
      ) : null}
    </>
  );
}
