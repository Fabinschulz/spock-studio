import { ErrorState, PageSection, ResourceView, StatusChip } from '@/shared/components';
import { RefreshButton } from '@/shared/components/ui/molecules';
import type { Compatibility, TechnologyProfile } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { Button, Drawer } from '@mariliz/ui-kit';
import { useState } from 'react';

import { technologyChips } from '../../domain/technology-chips';
import type { ProjectProfile } from '../../hooks/use-project-profile';
import styles from '../../project-page.module.scss';
import { ProfileDetail } from './profile-detail';

const CHIP_LIMIT = 8;

/** As tecnologias do projeto como chips, com a versão e, onde o catálogo cobre, a situação de suporte. */
export function TechnologiesSection({ profile }: { profile: ProjectProfile }) {
  return (
    <PageSection
      variant="panel"
      title="Tecnologias"
      description="Linguagens, frameworks e bibliotecas do projeto. Só leitura."
      action={
        profile.resource.status === 'ready' ? (
          <RefreshButton
            label="Atualizar perfil"
            busy={profile.refreshing}
            busyLabel="Atualizando…"
            onClick={() => void profile.refresh()}
          />
        ) : null
      }
    >
      {profile.refreshError ? (
        <ErrorState onRetry={() => void profile.refresh()}>{profile.refreshError}</ErrorState>
      ) : null}
      <ResourceView
        resource={profile.resource}
        loading="Montando o perfil do projeto…"
        fallbackError="Não foi possível montar o perfil."
      >
        {(result) =>
          result.profile ? (
            <TechnologiesContent profile={result.profile} compatibility={result.compatibility ?? null} />
          ) : null
        }
      </ResourceView>
    </PageSection>
  );
}

function TechnologiesContent({
  profile,
  compatibility
}: {
  profile: TechnologyProfile;
  compatibility: Compatibility | null;
}) {
  const [open, setOpen] = useState(false);
  const chips = technologyChips(profile, compatibility);
  const count = chips.length;
  const hasSupport = chips.some((chip) => chip.support !== null);

  return (
    <>
      {count === 0 ? <p>A análise não identificou nenhuma tecnologia.</p> : null}
      {count > 0 ? (
        <ul className={styles.techChips} aria-label="Tecnologias em destaque">
          {chips.slice(0, CHIP_LIMIT).map((chip) => (
            <li key={chip.id}>
              <StatusChip tone={chip.support?.tone ?? 'neutral'}>
                {chip.name}
                {chip.version ? <span className={styles.techVersion}>{chip.version}</span> : null}
                {chip.support ? <span className={styles.techSupport}>· {chip.support.label}</span> : null}
              </StatusChip>
            </li>
          ))}
          {count > CHIP_LIMIT ? (
            <li>
              <button
                type="button"
                className={styles.moreChip}
                aria-label={`Mais ${count - CHIP_LIMIT} tecnologias: ver detalhes do perfil`}
                onClick={() => setOpen(true)}
              >
                +{count - CHIP_LIMIT}
              </button>
            </li>
          ) : null}
        </ul>
      ) : null}
      {count > 0 && !hasSupport ? (
        <p className={styles.meta}>O catálogo de versões não cobre estas tecnologias: sem situação de suporte.</p>
      ) : null}

      <div className={styles.profileFoot}>
        <Button type="button" variant="outlined" onClick={() => setOpen(true)}>
          Ver detalhes do perfil
        </Button>
        <span className={styles.meta}>Analisado {formatEngineDate(profile.analyzedAt)}</span>
      </div>

      <Drawer
        anchor="right"
        open={open}
        onClose={() => setOpen(false)}
        title="Detalhes do perfil"
        description={
          count === 0
            ? 'Nenhuma tecnologia identificada nesta análise.'
            : count === 1
              ? '1 tecnologia lida no projeto.'
              : `${count} tecnologias lidas no projeto.`
        }
        closeLabel="Fechar o detalhe"
      >
        <ProfileDetail profile={profile} compatibility={compatibility} />
      </Drawer>
    </>
  );
}
