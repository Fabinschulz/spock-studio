import { Disclosure } from '@/shared/components';

import { greetingFor } from './greeting';
import styles from './hero.module.scss';

interface HeroProps {
  /** O projeto aberto: a saudação diz onde o trabalho vai acontecer, sem a pessoa precisar procurar. */
  projectName?: string | null;
  /** Contagem curta ao lado do contexto (ex.: progresso dos primeiros passos). */
  meta?: string | null;
}

export function Hero({ projectName = null, meta = null }: HeroProps) {
  return (
    <header className={styles.hero}>
      <div className={styles.main}>
        <div className={styles.eyebrow} aria-label="Contexto do Início">
          <p className={styles.chip}>
            <span className={styles.dot} aria-hidden="true" />
            <span>{greetingFor(new Date())}</span>
          </p>
          <p className={styles.chip}>
            <span className={styles.chipLabel}>Projeto</span>
            <span className={styles.context}>{projectName ?? 'Nenhum projeto aberto'}</span>
          </p>
          {meta ? (
            <p className={styles.chip}>
              <span className={styles.chipLabel}>Progresso</span>
              <span className={styles.meta}>{meta}</span>
            </p>
          ) : null}
        </div>
        <h1 className={styles.title}>
          Olá! O que você deseja <span className={styles.accent}>realizar hoje?</span>
        </h1>
        <p className={styles.text}>
          Descreva o que precisa ou escolha uma atividade. Nada muda no seu projeto sem a sua aprovação.
        </p>
        <Disclosure summary="Como funciona o Início" className={styles.details}>
          <p>
            O preparo lê o projeto e monta o plano. Você confirma o próximo passo; nada é aplicado sem a sua aprovação.
          </p>
        </Disclosure>
      </div>
    </header>
  );
}
