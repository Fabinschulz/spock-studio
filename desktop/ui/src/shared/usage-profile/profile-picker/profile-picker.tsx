import { AppIcon } from '@/shared/components';
import { MOTION, gsap, useMotion } from '@/shared/motion';
import { cn } from '@/shared/utils';
import { Button, Checkbox, Drawer } from '@mariliz/ui-kit';
import { useRef, useState } from 'react';

import {
  USAGE_PROFILES,
  describeConnections,
  normalizeProfiles,
  type UsageProfile,
  type UsageProfileId
} from '../profiles';
import styles from './profile-picker.module.scss';

export interface ProfilePickerProps {
  value: readonly UsageProfileId[];
  onChange: (next: UsageProfileId[]) => void;
  /** `showcase` é a primeira abertura, com os cartões em destaque; `compact` cabe numa seção de Configurações. */
  variant?: 'showcase' | 'compact';
  /** O texto que explica a escolha, já na tela: entra como descrição do grupo. */
  describedBy?: string;
}

/**
 * A escolha dos perfis de utilização, a mesma na primeira abertura e em Configurações. Cada cartão é um checkbox: Tab passa
 * de um a outro, Espaço marca, e o estado aparece pela marca e pela borda, não só pela cor. O que cada perfil põe à mão fica
 * atrás de "Ver o que inclui", num painel lateral, para o cartão dizer só o essencial.
 */
export function ProfilePicker({ value, onChange, variant = 'showcase', describedBy }: ProfilePickerProps) {
  const root = useRef<HTMLFieldSetElement>(null);
  const motion = useRef<gsap.Context | null>(null);
  const [details, setDetails] = useState<UsageProfile | null>(null);

  // O contexto só existe com movimento permitido: sem ele, marcar e desmarcar não anima.
  useMotion(root, (context) => {
    motion.current = context;
    return () => {
      motion.current = null;
    };
  });

  const toggle = (id: UsageProfileId) => {
    const selecting = !value.includes(id);
    onChange(selecting ? normalizeProfiles([...value, id]) : value.filter((item) => item !== id));
    if (selecting) {
      motion.current?.add(() => {
        gsap.fromTo(
          `[data-glyph="${id}"]`,
          { scale: 0.82 },
          { scale: 1, duration: MOTION.slow, ease: 'back.out(2.4)', clearProps: 'transform' }
        );
      });
    }
  };

  const detailsSelected = details ? value.includes(details.id) : false;

  return (
    <>
      <fieldset ref={root} className={cn(styles.root, styles[variant])} aria-describedby={describedBy}>
        <legend className="visually-hidden">Perfis de utilização</legend>
        <div className={styles.grid}>
          {USAGE_PROFILES.map((profile) => {
            const checked = value.includes(profile.id);
            return (
              <div
                key={profile.id}
                className={cn(styles.card, checked && styles.selected)}
                data-profile-card
                data-selected={checked || undefined}
              >
                <Checkbox
                  checked={checked}
                  onChange={() => toggle(profile.id)}
                  labelProps={{ className: styles.hit }}
                  label={
                    <span className={styles.heading}>
                      <span className={styles.glyph} data-glyph={profile.id} aria-hidden="true">
                        <AppIcon name={profile.icon} size={variant === 'showcase' ? 'xl' : 'lg'} />
                      </span>
                      <span className={styles.name}>{profile.label}</span>
                    </span>
                  }
                  description={profile.summary}
                />
                <Button
                  type="button"
                  variant="text"
                  size="small"
                  className={styles.more}
                  aria-haspopup="dialog"
                  onClick={() => setDetails(profile)}
                >
                  Ver o que inclui <span className="visually-hidden">em {profile.label}</span>
                </Button>
              </div>
            );
          })}
        </div>
      </fieldset>

      <Drawer
        anchor="right"
        open={details !== null}
        onClose={() => setDetails(null)}
        title={details ? `Perfil ${details.label}` : undefined}
        description={details?.audience}
        closeLabel="Fechar o detalhe do perfil"
      >
        {details ? (
          <div className={styles.details}>
            <section aria-labelledby="perfil-recursos">
              <h3 id="perfil-recursos" className={styles.detailsTitle}>
                O que fica à mão
              </h3>
              <ul className={styles.resources}>
                {details.resources.map((resource) => (
                  <li key={resource}>{resource}</li>
                ))}
              </ul>
            </section>
            <section aria-labelledby="perfil-conexoes">
              <h3 id="perfil-conexoes" className={styles.detailsTitle}>
                Conexões que ajudam
              </h3>
              <p className={styles.detailsText}>
                {describeConnections(details)}. Nenhuma é obrigatória para começar: o Spock avisa quando um pedido
                precisar dela.
              </p>
            </section>
            <p className={styles.detailsNote}>
              O perfil organiza o menu e as sugestões. Ele não concede permissões: o que o Spock pode fazer continua
              vindo das conexões e da política de cada projeto.
            </p>
            <Button
              type="button"
              variant={detailsSelected ? 'outlined' : 'contained'}
              size="small"
              onClick={() => toggle(details.id)}
            >
              {detailsSelected ? `Remover ${details.label}` : `Selecionar ${details.label}`}
            </Button>
          </div>
        ) : null}
      </Drawer>
    </>
  );
}
