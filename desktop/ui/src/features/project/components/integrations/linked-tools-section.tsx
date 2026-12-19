import { AppIcon, EmptyPanel, PageSection, ResourceView } from '@/shared/components';
import { pathTo } from '@/shared/routing';
import { Button } from '@mariliz/ui-kit';

import styles from '../../project-page.module.scss';
import type { ProjectProfile } from '../../hooks/use-project-profile';

/** As ferramentas externas (repositório, gestão) vinculadas a este projeto, como o perfil as registra. */
export function LinkedToolsSection({ profile }: { profile: ProjectProfile }) {
  return (
    <PageSection
      variant="panel"
      title="Ferramentas externas vinculadas"
      description="Repositório e gestão ligados a este projeto."
    >
      <ResourceView
        resource={profile.resource}
        loading="Lendo as ferramentas vinculadas…"
        fallbackError="Não foi possível ler as ferramentas vinculadas."
      >
        {(result) => {
          const connections = result.profile?.connections ?? [];
          return connections.length === 0 ? (
            <EmptyPanel
              compact
              icon={<AppIcon name="connections" size="lg" />}
              title="Nenhuma ferramenta vinculada"
              actions={
                <Button type="button" variant="outlined" href={pathTo('integrations')}>
                  Vincular em Conexões › Serviços
                </Button>
              }
            >
              Sem vínculo, o Spock não lê tickets nem repositório deste projeto.
            </EmptyPanel>
          ) : (
            <ul className={styles.rows} aria-label="Ferramentas externas vinculadas">
              {connections.map((connection) => (
                <li key={`${connection.role}:${connection.resource}`} className={styles.row}>
                  <span>
                    <span className={styles.rowTitle}>{connection.resource}</span>
                    <span className={styles.meta}> · {connection.role}</span>
                  </span>
                  <span className={styles.end}>{connection.provider}</span>
                </li>
              ))}
            </ul>
          );
        }}
      </ResourceView>
    </PageSection>
  );
}
