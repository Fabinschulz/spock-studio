import { AppIcon, CheckTiles } from '@/shared/components';
import { MOTION, gsap, motionAllowed, staggerIn, useMotion } from '@/shared/motion';
import { USAGE_PROFILES, saveUsageProfiles, type UsageProfileId } from '@/shared/usage-profile';
import { Button } from '@mariliz/ui-kit';
import { useRef, useState } from 'react';

import styles from './profile-setup.module.scss';

const OPTIONS = USAGE_PROFILES.map((profile) => ({
  value: profile.id,
  label: profile.label,
  icon: <AppIcon name={profile.icon} size="lg" />,
  description: (
    <>
      <p>{profile.audience}</p>
      <ul className={styles.resources} aria-label={`Recursos de ${profile.label}`}>
        {profile.resources.map((resource) => (
          <li key={resource}>{resource}</li>
        ))}
      </ul>
    </>
  )
}));

/**
 * A primeira coisa que o Spock pergunta, antes de qualquer menu: como a pessoa vai usá-lo. Pede só isso. Projeto, conexões e
 * modelo de IA aparecem depois, na conversa, quando um pedido precisar deles.
 */
export function ProfileSetup() {
  const root = useRef<HTMLDivElement>(null);
  const [selected, setSelected] = useState<UsageProfileId[]>([]);
  const [leaving, setLeaving] = useState(false);

  useMotion(root, () => {
    gsap
      .timeline({ defaults: { ease: MOTION.ease } })
      .add(staggerIn('[data-reveal]', { duration: MOTION.slow }))
      .add(staggerIn('[data-tile]', { y: 16, duration: MOTION.slow, stagger: 0.07 }), '-=0.2');
  });

  // Ao confirmar, a tela sai antes de o ambiente entrar; com movimento reduzido (ou sem animação), troca direto.
  const confirm = () => {
    if (selected.length === 0 || leaving) return;
    setLeaving(true);
    const save = () => saveUsageProfiles(selected);
    const element = root.current;
    if (!element || !motionAllowed()) {
      save();
      return;
    }
    gsap.to(element, { opacity: 0, y: -MOTION.rise, duration: MOTION.base, ease: 'power2.in', onComplete: save });
  };

  return (
    <div ref={root} className={styles.root}>
      <div className={styles.content}>
        <header className={styles.header}>
          <p className={styles.eyebrow} data-reveal>
            Boas-vindas ao Spock
          </p>
          <h1 className={styles.title} data-reveal>
            Como você pretende utilizar o SPOCK?
          </h1>
          <p className={styles.subtitle} data-reveal>
            Vamos preparar seu ambiente de trabalho com as ferramentas e experiências mais relevantes para suas
            atividades.
          </p>
        </header>

        <CheckTiles
          legend="Perfis de utilização"
          hideLegend
          hint="Escolha um ou combine dois ou os três: o menu passa a mostrar o que cada perfil usa."
          size="large"
          options={OPTIONS}
          value={selected}
          onChange={setSelected}
        />

        <footer className={styles.footer} data-reveal>
          <p className={styles.note}>
            Fica guardado só neste computador e muda quando quiser em Configurações › Perfil de utilização. O perfil
            organiza a tela; o que o Spock pode fazer continua vindo das conexões e da política de cada projeto.
          </p>
          <Button
            type="button"
            variant="contained"
            size="large"
            disabled={selected.length === 0 || leaving}
            onClick={confirm}
          >
            Começar
          </Button>
        </footer>
        {selected.length === 0 ? (
          <span className="visually-hidden" role="status">
            Escolha ao menos um perfil para começar.
          </span>
        ) : null}
      </div>
    </div>
  );
}
