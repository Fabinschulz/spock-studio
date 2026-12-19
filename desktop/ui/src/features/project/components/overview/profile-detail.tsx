import { pathTo } from '@/shared/routing';
import type { Compatibility, TechnologyProfile } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';

import { CONFIDENCE_LABEL, changeText, toolKindLabel } from '../../domain/profile-labels';
import styles from '../../project-page.module.scss';

const HISTORY_SHOWN = 10;
const ATTENTION = new Set(['incompatible', 'end-of-life', 'maintenance', 'preview', 'unknown']);

/** A situação orienta os agentes a trabalhar na versão do projeto; atualizar é uma modernização à parte. */
function VersionsList({ compatibility }: { compatibility: Compatibility }) {
  return (
    <>
      <h3 className={styles.subsection}>Versões e suporte</h3>
      <p className={styles.meta}>
        Os agentes trabalham nas versões do projeto. Catálogo de versões de{' '}
        {formatEngineDate(compatibility.catalogGeneratedAt)}
        {compatibility.catalogStale ? ', possivelmente desatualizado' : ''}.
      </p>
      <ul className={styles.rows} aria-label="Versões e suporte">
        {compatibility.modules.map((module) => (
          <li key={`${module.root}:${module.technologyId}:${module.origin}`} className={styles.row}>
            <span>
              <span className={styles.rowTitle}>
                {module.name} {module.version ?? '(sem versão)'}
              </span>
              <span className={styles.meta}>
                {' '}
                · em {module.root} · {module.reason}
                {module.confirmed ? '' : ' Versão lida de uma faixa declarada.'}
              </span>
            </span>
            <span className={`${styles.end} ${ATTENTION.has(module.status) ? styles.warning : ''}`}>
              {module.statusLabel}
            </span>
          </li>
        ))}
      </ul>
    </>
  );
}

/** O conteúdo da gaveta "Detalhes do perfil": tudo o que a leitura do projeto sabe, sem repetir o resumo da tela. */
export function ProfileDetail({
  profile,
  compatibility
}: {
  profile: TechnologyProfile;
  compatibility: Compatibility | null;
}) {
  return (
    <div className={styles.entryDetail}>
      <ul className={styles.rows} aria-label="Tecnologias">
        {profile.technologies.map((technology) => (
          <li key={technology.id} className={styles.row}>
            <span>
              <span className={styles.rowTitle}>{technology.name}</span>
              <span className={styles.meta}>
                {' '}
                · {technology.category} ·{' '}
                {technology.versions.length > 0 ? technology.versions.join(', ') : 'versão não declarada'} · em{' '}
                {technology.roots.join(', ')}
              </span>
            </span>
            <span className={styles.end}>{CONFIDENCE_LABEL[technology.confidence]}</span>
          </li>
        ))}
      </ul>

      {compatibility && compatibility.modules.length > 0 ? <VersionsList compatibility={compatibility} /> : null}

      {profile.tooling.length > 0 ? (
        <ul className={styles.rows} aria-label="Ferramentas">
          {/* Dois módulos do projeto podem declarar a mesma ferramenta: a posição desempata a chave. */}
          {profile.tooling.map((tool, index) => (
            <li key={`${tool.kind}:${tool.name}:${index}`} className={styles.row}>
              <span>
                <span className={styles.rowTitle}>{toolKindLabel(tool.kind)}</span>{' '}
                {tool.command ? (
                  <span className={styles.mono}>{tool.command}</span>
                ) : (
                  <span className={styles.meta}>{tool.name}</span>
                )}
              </span>
            </li>
          ))}
        </ul>
      ) : null}

      <h3 className={styles.subsection}>Conexões</h3>
      {profile.connections.length === 0 ? (
        <p className={styles.meta}>
          Nenhuma ferramenta externa vinculada. Vincule repositório e gestão em{' '}
          <Button type="button" variant="text" href={pathTo('integrations')}>
            Conexões › Serviços
          </Button>
          .
        </p>
      ) : (
        <ul className={styles.plainList}>
          {profile.connections.map((connection) => (
            <li key={`${connection.role}:${connection.resource}`}>
              <span className={styles.rowTitle}>{connection.role}:</span> {connection.resource}
            </li>
          ))}
        </ul>
      )}

      <h3 className={styles.subsection}>Como o Harness atende este perfil</h3>
      <ul className={styles.plainList}>
        {profile.harness.map((guidance) => (
          <li key={guidance.technology}>
            <span className={styles.rowTitle}>{guidance.technology}:</span>{' '}
            <span className={guidance.covered ? undefined : styles.warning}>{guidance.detail}</span>
          </li>
        ))}
      </ul>

      <h3 className={styles.subsection}>Histórico de mudanças ({profile.history.length})</h3>
      {profile.history.length === 0 ? (
        <p className={styles.meta}>Nenhuma mudança registrada ainda.</p>
      ) : (
        <ul className={styles.plainList} aria-label="Histórico de mudanças">
          {profile.history.slice(0, HISTORY_SHOWN).map((change, index) => (
            <li key={`${change.at}:${index}`}>
              <span className={styles.meta}>{formatEngineDate(change.at)}:</span> {changeText(change)}
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
