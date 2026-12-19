import { plural } from '@/shared/utils';
import { useMemo } from 'react';

import { splitPromptSections } from '../../domain/prompt-sections';
import styles from './prompt-sections.module.scss';

interface PromptSectionsProps {
  /** O pedido ao agente, igual ao que o botão copia. */
  prompt: string;
  /** Abre o texto completo: quando a cópia falhou, a pessoa precisa dele à vista para copiar à mão. */
  open?: boolean;
}

/**
 * O pedido ao agente lido por seções: primeiro o que há nele, em uma linha cada, depois o texto completo com um título por seção.
 * O conteúdo não muda; só deixa de ser uma parede de texto em CAIXA ALTA.
 */
export function PromptSections({ prompt, open = false }: PromptSectionsProps) {
  const sections = useMemo(() => splitPromptSections(prompt), [prompt]);

  return (
    <div className={styles.root}>
      <ul className={styles.contents} aria-label="O que está no texto">
        {sections.map((section, index) => (
          <li key={`${section.id}:${index}`} className={styles.item}>
            <span className={styles.name}>{section.title}</span>
            <span className={styles.count}>{plural(section.lines, 'linha', 'linhas')}</span>
            <span className={styles.summary}>{section.summary}</span>
          </li>
        ))}
      </ul>
      <details className={styles.full} open={open}>
        <summary>Ver o texto completo</summary>
        {sections.map((section, index) => (
          <section key={`${section.id}:${index}`} className={styles.block} aria-label={section.title}>
            <h4 className={styles.blockTitle}>{section.title}</h4>
            <pre className={styles.text}>{section.text.trimEnd()}</pre>
          </section>
        ))}
      </details>
    </div>
  );
}
