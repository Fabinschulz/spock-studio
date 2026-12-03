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
        <p className={styles.eyebrow}>
          <span className={styles.dot} aria-hidden="true" />
          <span>{greetingFor(new Date())}</span>
          <span className={styles.separator} aria-hidden="true">
            ·
          </span>
          <span className={styles.context}>{projectName ?? 'Nenhum projeto aberto'}</span>
          {meta ? (
            <>
              <span className={styles.separator} aria-hidden="true">
                ·
              </span>
              <span className={styles.meta}>{meta}</span>
            </>
          ) : null}
        </p>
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
