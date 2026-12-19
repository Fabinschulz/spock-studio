import { Disclosure } from '@/shared/components';
import type { Connection, ConnectionReach, Connector, IdeLevel } from '@/shared/schema';

import { CONNECTION_STATUS, impactText } from '../../domain/labels';
import styles from '../../integrations-page.module.scss';

/** Quando o projeto não está autorizado neste computador, o motor não conhece o nome: a tela diz isso, em vez de inventar um. */
const UNKNOWN_PROJECT = 'Projeto que não está aberto neste computador';

export function ConnectionReachSummary({
  connection,
  connector,
  reach
}: {
  connection: Connection;
  connector: Connector | undefined;
  /** Nulo quando o motor não respondeu: a tela diz que não conseguiu, em vez de mostrar um resumo vazio que pareceria verdade. */
  reach: ConnectionReach | null;
}) {
  if (reach === null)
    return <p className={styles.hint}>O resumo do que esta conexão alcança não pôde ser lido agora.</p>;

  const name = connector?.name ?? connection.provider;
  return (
    <Disclosure summary="O que esta conexão alcança">
      <dl className={styles.reach}>
        <dt>Com qual conta o Spock Studio entra, e ela está funcionando?</dt>
        <dd>
          {connection.account} · {CONNECTION_STATUS[connection.status].label}
        </dd>

        <dt>Em quais projetos esta conexão é usada, e com qual recurso?</dt>
        <dd>
          {reach.projects.length === 0 ? (
            'Em nenhum projeto ainda.'
          ) : (
            <ul className={styles.plainList}>
              {reach.projects.map((project) => (
                <li key={`${project.projectId}:${project.resource}`}>
                  {project.projectName ?? UNKNOWN_PROJECT}: <span className={styles.mono}>{project.resourceName}</span>
                </li>
              ))}
            </ul>
          )}
        </dd>

        <dt>O que o Spock Studio lê de lá, e o que pode fazer?</dt>
        <dd>
          {reach.projects.length > 0 ? (
            <ul className={styles.plainList}>
              {reach.projects.map((project) => (
                <li key={`${project.projectId}:${project.resource}`}>
                  {project.resourceName}: {project.dataKinds.map((kind) => kind.label).join(', ')}
                </li>
              ))}
            </ul>
          ) : null}
          <p>{impactText(reach.impact, name)}</p>
        </dd>

        <dt>Os agentes de IA podem usar esses dados como contexto?</dt>
        <dd>
          {reach.projects.length === 0 ? (
            'Não há dado desta conexão em nenhum projeto.'
          ) : (
            <ul className={styles.plainList}>
              {reach.projects.map((project) => (
                <li key={`${project.projectId}:${project.resource}`}>
                  {project.resourceName}: {project.feedsKnowledge ? 'Sim.' : 'Não.'}{' '}
                  {project.feedsKnowledge ? CONTEXT_YES : CONTEXT_NO} {IDE_REACH[project.ide]}
                </li>
              ))}
            </ul>
          )}
          <p className={styles.hint}>
            A decisão é de cada projeto, no vínculo dele, e começa em &quot;Não&quot;. Vale para o assistente gerencial
            e para o índice de conhecimento dos agentes de engenharia.
          </p>
        </dd>
      </dl>
    </Disclosure>
  );
}

const CONTEXT_YES =
  'Os itens entram no índice dos agentes de engenharia (chave, título, tipo, situação, rótulos, datas e marcos, sem responsáveis) e vão ao provedor de IA, marcados como fonte externa, quando um agente os recupera. Títulos de itens citados em riscos também entram no que o assistente gerencial envia, mas só quando todas as fontes do projeto autorizam.';

const IDE_REACH: Record<IdeLevel, string> = {
  none: 'Às IDEs conectadas não chega nada desta fonte.',
  summary: 'Às IDEs conectadas chegam só números, estados e datas, nunca os títulos dos itens.',
  items:
    'Às IDEs conectadas chegam números e, do item que pedirem pelo id, título, situação, prazo e demais dados, sem a descrição.',
  full: 'Às IDEs conectadas chegam números e, do item que pedirem pelo id, os dados e a descrição, que vai marcada como texto de terceiros.'
};

const CONTEXT_NO =
  'Nenhum item entra no índice dos agentes de engenharia, e ao assistente gerencial vão só números, datas e identificadores de itens, nunca os títulos.';
