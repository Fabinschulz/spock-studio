import styles from '../first-run.module.scss';

interface StageHeadingProps {
  eyebrow: string;
  title: string;
  lead: string;
  leadId?: string;
}

/**
 * O cabeçalho de cada etapa. O título recebe o foco ao trocar de etapa (`tabIndex=-1`): o leitor de tela anuncia onde a pessoa
 * chegou e o Tab segue dali.
 */
export function StageHeading({ eyebrow, title, lead, leadId }: StageHeadingProps) {
  return (
    <header className={styles.heading}>
      <p className={styles.eyebrow} data-reveal>
        {eyebrow}
      </p>
      <h1 className={styles.title} tabIndex={-1} data-reveal data-stage-title>
        {title}
      </h1>
      <p id={leadId} className={styles.lead} data-reveal>
        {lead}
      </p>
    </header>
  );
}
