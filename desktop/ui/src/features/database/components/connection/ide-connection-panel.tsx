import { InlineNotice, StatusChip } from '@/shared/components';
import { paths } from '@/shared/routing/paths';
import type { DatabaseIde, DatabaseView } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';

import { engineLabel } from '../../domain/connection-form';
import { ideDatabaseRows, ideFileRows, needsHarnessPlan } from '../../domain/ide-connection';
import styles from './ide-connection-panel.module.scss';

interface IdeConnectionPanelProps {
  ide: DatabaseIde;
  databases: readonly DatabaseView[];
}

/**
 * Como a IDE alcança os bancos do projeto: o que o plano do Harness gravou (o arquivo do DBHub e a chave `spock-db` de cada IDE) e
 * quais bancos chegam lá nesta máquina. Só lê: quem grava, com o diff e a aprovação, é o plano em Configurar.
 */
export function IdeConnectionPanel({ ide, databases }: IdeConnectionPanelProps) {
  const files = ideFileRows(ide);
  const reached = ideDatabaseRows(databases);

  return (
    <section className={styles.panel} aria-label="Conexão para as IDEs">
      <header>
        <h3 className={styles.title}>Como as IDEs alcançam o banco</h3>
        <p className={styles.lead}>
          O projeto guarda só o que é da equipe: o arquivo do DBHub e a chave <code>spock-db</code> de cada IDE. O
          endereço, o usuário e a senha ficam neste computador, a senha no cofre do sistema, e o comando{' '}
          <code>spock db</code> os entrega ao DBHub quando a IDE inicia. A IDE só consulta, com limite de linhas.
        </p>
      </header>

      {needsHarnessPlan(ide) ? (
        <InlineNotice tone="info" title="Falta gravar ou regravar algo no projeto">
          Esta tela só mostra o estado. Abra{' '}
          <Button type="button" variant="text" size="small" href={paths.configure}>
            Configurar
          </Button>
          : o plano do Harness grava estes arquivos e mostra o diff, sem credencial, antes de você aprovar.
        </InlineNotice>
      ) : null}

      <div>
        <h4 className={styles.heading}>Arquivos do projeto</h4>
        <ul className={styles.rows} aria-label="Arquivos que ligam o banco à IDE">
          {files.map((row) => (
            <li key={row.id} className={styles.row}>
              <div className={styles.rowHead}>
                <div className={styles.rowTitles}>
                  <span className={styles.rowTitle}>{row.title}</span>
                  <span className={styles.path}>{row.path}</span>
                </div>
                <StatusChip tone={row.tone}>{row.label}</StatusChip>
              </div>
              {row.hint ? <p className={styles.hint}>{row.hint}</p> : null}
            </li>
          ))}
        </ul>
        {ide.entries.length === 0 ? (
          <p className={styles.hint}>
            Nenhuma IDE do projeto tem a chave <code>spock-db</code> ainda, e o spock.yaml não lista o ambiente de IA.
          </p>
        ) : null}
      </div>

      <div>
        <h4 className={styles.heading}>Bancos declarados neste computador</h4>
        {reached.length > 0 ? (
          <ul className={styles.rows} aria-label="Bancos declarados e a IDE">
            {reached.map((row) => (
              <li key={row.id} className={styles.row}>
                <div className={styles.rowHead}>
                  <div className={styles.rowTitles}>
                    <span className={styles.rowTitle}>{row.id}</span>
                    <span className={styles.path}>{engineLabel(row.engine)}</span>
                  </div>
                  <StatusChip tone={row.reaches ? 'success' : 'warning'}>
                    {row.reaches ? 'Pronto neste computador' : 'Fica de fora da IDE'}
                  </StatusChip>
                </div>
                {row.reason ? <p className={styles.hint}>{row.reason}</p> : null}
              </li>
            ))}
          </ul>
        ) : (
          <p className={styles.hint}>Nenhum banco está declarado no spock.yaml deste projeto.</p>
        )}
      </div>
    </section>
  );
}
