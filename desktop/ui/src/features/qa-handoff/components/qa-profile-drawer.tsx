import { InlineNotice } from '@/shared/components/ui';
import { describeProfiles, saveUsageProfiles, USAGE_PROFILES, type UsageProfileId } from '@/shared/usage-profile';
import { Button, Drawer } from '@mariliz/ui-kit';
import { useState } from 'react';

import { QUALITY_PROFILE } from '../domain/offer';
import styles from './qa-offer.module.scss';

interface QaProfileDrawerProps {
  open: boolean;
  onClose: () => void;
  /** Os perfis que a pessoa tem agora. */
  profiles: readonly UsageProfileId[];
}

const quality = USAGE_PROFILES.find((profile) => profile.id === QUALITY_PROFILE);

/**
 * Habilitar o perfil de Qualidade sem sair da execução. O perfil é só preferência de tela deste computador (menu e atalhos): a
 * própria mudança de perfil é a ação da pessoa e fica guardada localmente, sem tocar em GitHub, Jira ou no motor.
 */
export function QaProfileDrawer({ open, onClose, profiles }: QaProfileDrawerProps) {
  const [outcome, setOutcome] = useState<{ saved: boolean } | null>(null);
  const has = profiles.includes(QUALITY_PROFILE);

  if (!quality) return null;

  function add() {
    setOutcome({ saved: saveUsageProfiles([...profiles, QUALITY_PROFILE]) });
  }

  function close() {
    setOutcome(null);
    onClose();
  }

  return (
    <Drawer
      anchor="right"
      open={open}
      onClose={close}
      title="Perfil Qualidade"
      description="Você continua nesta execução: nada aqui muda a tarefa nem o Pull Request."
      closeLabel="Fechar o perfil Qualidade"
    >
      <div className={styles.drawerBody}>
        <p className={styles.text}>
          {quality.summary} {quality.audience}
        </p>

        <section className={styles.section} aria-label="O que o perfil Qualidade traz">
          <h3 className={styles.subtitle}>O que o perfil traz à mão</h3>
          <ul className={styles.bullets}>
            {quality.resources.map((resource) => (
              <li key={resource}>{resource}</li>
            ))}
          </ul>
        </section>

        <p className={styles.note}>
          O perfil só muda o que o menu e os atalhos mostram neste computador. Ele não dá nem tira nenhuma permissão e
          você pode tirá-lo depois, nas Configurações.
        </p>

        {has ? (
          <InlineNotice tone="success">
            {outcome && !outcome.saved
              ? 'Perfil Qualidade adicionado, mas só vale até fechar o aplicativo: este computador não deixou guardar a escolha.'
              : `Perfil Qualidade adicionado. Seus perfis agora: ${describeProfiles(profiles)}.`}
          </InlineNotice>
        ) : (
          <p className={styles.note}>
            Seus perfis agora: {describeProfiles(profiles) || 'nenhum escolhido'}. Com a adição:{' '}
            {describeProfiles([...profiles, QUALITY_PROFILE])}.
          </p>
        )}

        <div className={styles.actions}>
          {has ? (
            <Button variant="contained" size="small" onClick={close}>
              Voltar à execução
            </Button>
          ) : (
            <>
              <Button variant="contained" size="small" onClick={add}>
                Adicionar o perfil Qualidade
              </Button>
              <Button variant="text" size="small" onClick={close}>
                Agora não
              </Button>
            </>
          )}
        </div>
      </div>
    </Drawer>
  );
}
