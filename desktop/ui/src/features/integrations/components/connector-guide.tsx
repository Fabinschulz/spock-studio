import { openExternalLink } from '@/shared/api';
import { Button } from '@mariliz/ui-kit';

import type { ConnectorGuide as Guide } from '../domain/connector-guide';
import styles from '../integrations-page.module.scss';

/** Passo a passo para criar a credencial, com o link direto para a página certa. */
export function ConnectorGuide({ guide }: { guide: Guide }) {
  return (
    <section className={styles.guide} aria-label={guide.title}>
      <h3 className={styles.guideTitle}>{guide.title}</h3>
      <ol className={styles.steps}>
        {guide.steps.map((step) => (
          <li key={step}>{step}</li>
        ))}
      </ol>
      <div className={styles.actions}>
        <Button type="button" variant="outlined" onClick={() => void openExternalLink(guide.link.url)}>
          {guide.link.label}
        </Button>
      </div>
      <p className={styles.hint}>
        Se a página não abrir, copie este endereço: <span className={styles.url}>{guide.link.url}</span>
      </p>
      <p className={styles.hint}>{guide.afterNote}</p>
    </section>
  );
}
