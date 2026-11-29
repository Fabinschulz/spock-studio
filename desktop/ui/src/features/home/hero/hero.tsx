import { greetingFor } from './greeting';
import styles from './hero.module.scss';

interface HeroProps {
  /** O projeto aberto: a saudação diz onde o trabalho vai acontecer, sem a pessoa precisar procurar. */
  projectName?: string | null;
}

export function Hero({ projectName = null }: HeroProps) {
  return (
    <header className={styles.hero}>
      <div className={styles.main}>
        <p className={styles.eyebrow}>
          <span className={styles.dot} aria-hidden="true" />
          <span>{greetingFor(new Date())}</span>
          <span className={styles.separator} aria-hidden="true">
            ·
          </span>
          <span className={styles.context}>{projectName ?? 'Nenhum projeto aberto'}</span>
        </p>
        <h1 className={styles.title}>
          Olá! O que você deseja <span className={styles.accent}>realizar hoje?</span>
        </h1>
        <p className={styles.text}>
          Descreva o que precisa ou escolha uma atividade. Nada muda no seu projeto sem a sua aprovação.
        </p>
      </div>
    </header>
  );
}
