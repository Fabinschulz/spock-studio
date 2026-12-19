import { InlineNotice } from '@/shared/components';
import { paths } from '@/shared/routing/paths';
import type { DatabaseOverview } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';

import styles from './connection-notices.module.scss';

interface ConnectionNoticesProps {
  overview: DatabaseOverview;
  error: string | null;
  notice: string | null;
  warnings: readonly string[];
  /** O banco que existe só neste computador até o spock.yaml declará-lo. */
  needsPlan: string | null;
}

/**
 * O que a tela precisa dizer sobre o ambiente e sobre a última ação: cofre, id do projeto, Node do DBHub, o resultado de
 * salvar, remover ou conferir. Cada aviso some quando deixa de valer.
 */
export function ConnectionNotices({ overview, error, notice, warnings, needsPlan }: ConnectionNoticesProps) {
  const { node } = overview;
  return (
    <div className={styles.notices}>
      {!overview.vaultAvailable ? (
        <InlineNotice tone="warning" title={`${overview.vaultName} indisponível`}>
          {overview.vaultHint ?? 'Este sistema não oferece armazenamento protegido de credenciais.'} Sem ele o Spock não
          guarda a senha, então os bancos de rede não podem ser configurados aqui. O SQLite não precisa dele.
        </InlineNotice>
      ) : null}
      {/* Sem nenhum banco, a explicação e a ação ficam no estado vazio, que mostra a etapa em que o projeto está. */}
      {overview.stableId === null && overview.databases.length > 0 ? (
        <InlineNotice tone="warning" title="O projeto ainda não tem id">
          <p>
            Planeje e aplique o Harness em Configurar para gravar o id no spock.yaml; só então o banco pode ser
            configurado.
          </p>
          <Button type="button" variant="outlined" size="small" href={paths.configure}>
            Configurar
          </Button>
        </InlineNotice>
      ) : null}
      {node?.state === 'ok' ? (
        // Tudo certo não merece um aviso: vira uma linha de estado.
        <p className={styles.status}>
          <strong>Node.js para o DBHub</strong> <span>{node.message}</span>
        </p>
      ) : node ? (
        <InlineNotice tone="warning" title="Node.js para o DBHub">
          {node.message}. Sem um Node que sirva, o DBHub não inicia e nenhum banco chega à IDE. Instale ou atualize o
          Node.js e use "Testar conexão".
        </InlineNotice>
      ) : null}
      {error ? (
        <InlineNotice tone="danger">{error}</InlineNotice>
      ) : notice ? (
        <InlineNotice tone="success">{notice}</InlineNotice>
      ) : null}
      {warnings.length > 0 ? (
        <InlineNotice tone="warning" title="O banco foi salvo, mas pede atenção">
          <ul className={styles.plainList} aria-label="Avisos do banco">
            {warnings.map((warning) => (
              <li key={warning}>{warning}</li>
            ))}
          </ul>
        </InlineNotice>
      ) : null}
      {needsPlan ? (
        <InlineNotice tone="info" title="Falta declarar o banco no projeto">
          <p>
            O banco &quot;{needsPlan}&quot; só existe neste computador até o spock.yaml declará-lo. Em Configurar, o
            plano já traz a declaração, sem credencial, para você revisar e aprovar.
          </p>
          <Button type="button" variant="outlined" size="small" href={paths.configure}>
            Configurar
          </Button>
        </InlineNotice>
      ) : null}
    </div>
  );
}
