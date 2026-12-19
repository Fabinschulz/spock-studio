import type { EngineClient } from '@/shared/api';
import { MOTION, gsap, staggerIn, useMotion } from '@/shared/motion';
import { paths } from '@/shared/routing';
import { saveUsageProfiles, type UsageProfileId } from '@/shared/usage-profile';
import { useEffect, useRef, useState } from 'react';
import { useNavigate } from 'react-router';

import styles from './first-run.module.scss';
import { PreparingStage } from './stages/preparing-stage';
import { ProfilesStage } from './stages/profiles-stage';
import { WelcomeStage } from './stages/welcome-stage';

type Stage = 'welcome' | 'profiles' | 'preparing';

/**
 * A primeira abertura: boas-vindas, a escolha dos perfis e a preparação do ambiente, nessa ordem. A escolha só é guardada no
 * fim, ao abrir o Spock: até lá a pessoa pode voltar e ajustar, e o ambiente principal não aparece pela metade.
 */
export function FirstRunFlow({ client }: { client: EngineClient }) {
  const navigate = useNavigate();
  const root = useRef<HTMLDivElement>(null);
  const motion = useRef<gsap.Context | null>(null);
  const [stage, setStage] = useState<Stage>('welcome');
  const [profiles, setProfiles] = useState<UsageProfileId[]>([]);
  const [leaving, setLeaving] = useState(false);
  const firstStage = useRef(true);

  // Cada etapa entra com os elementos dela em sequência curta; a anterior já saiu, então não há o que desfazer além disso.
  useMotion(
    root,
    (context) => {
      motion.current = context;
      const entrance = gsap
        .timeline({ defaults: { ease: MOTION.ease } })
        .add(staggerIn('[data-reveal]', { duration: MOTION.slow }));
      // Seletor sem alvo faz o GSAP avisar no console: cada etapa anima só o que tem.
      if (stage === 'profiles') {
        entrance.add(staggerIn('[data-profile-card]', { y: 16, duration: MOTION.slow, stagger: 0.07 }), '-=0.25');
      }
      if (stage === 'welcome') {
        gsap.from('[data-emblem]', { scale: 0.8, duration: 0.6, ease: 'back.out(1.8)', clearProps: 'transform' });
      }
      return () => {
        motion.current = null;
      };
    },
    [stage]
  );

  // Ao trocar de etapa o foco vai para o título novo: quem usa teclado ou leitor de tela não fica num botão que sumiu.
  useEffect(() => {
    if (firstStage.current) {
      firstStage.current = false;
      return;
    }
    root.current?.querySelector<HTMLElement>('[data-stage-title]')?.focus();
  }, [stage]);

  /** A etapa atual sai antes da próxima entrar; sem movimento, troca direto. Os botões ficam parados durante a saída. */
  const go = (next: () => void) => {
    if (leaving) return;
    const context = motion.current;
    const content = root.current?.querySelector('[data-stage]');
    if (!context || !content) {
      next();
      return;
    }
    setLeaving(true);
    context.add(() => {
      gsap.to(content, {
        opacity: 0,
        y: -MOTION.rise,
        duration: MOTION.base,
        ease: 'power2.in',
        onComplete: () => {
          setLeaving(false);
          next();
        }
      });
    });
  };

  const finish = () =>
    go(() => {
      saveUsageProfiles(profiles);
      void navigate(paths.home, { replace: true });
    });

  return (
    <div ref={root} className={styles.root}>
      <div key={stage} className={styles.content} data-stage>
        {stage === 'welcome' ? <WelcomeStage busy={leaving} onStart={() => go(() => setStage('profiles'))} /> : null}
        {stage === 'profiles' ? (
          <ProfilesStage
            value={profiles}
            onChange={setProfiles}
            busy={leaving}
            onBack={() => go(() => setStage('welcome'))}
            onContinue={() => go(() => setStage('preparing'))}
          />
        ) : null}
        {stage === 'preparing' ? (
          <PreparingStage
            client={client}
            profiles={profiles}
            busy={leaving}
            onBack={() => go(() => setStage('profiles'))}
            onFinish={finish}
          />
        ) : null}
      </div>
    </div>
  );
}
