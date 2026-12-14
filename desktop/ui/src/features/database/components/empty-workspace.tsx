import { pathTo } from '@/shared/routing';
import {
  ArrowRightIcon,
  Button,
  CheckCircleIcon,
  DatabaseIcon,
  LayersIcon,
  PlusIcon,
  SecureLockIcon,
  ShareIcon,
  TerminalIcon
} from '@mariliz/ui-kit';
import type { ReactNode } from 'react';
import { useNavigate } from 'react-router';

import styles from './empty-workspace.module.scss';

const CAPABILITIES: readonly { icon: ReactNode; title: string; text: string }[] = [
  {
    icon: <TerminalIcon />,
    title: 'Consultas',
    text: 'SELECT com limite de linhas, plano de execução e consultas salvas.'
  },
  {
    icon: <LayersIcon />,
    title: 'Estrutura',
    text: 'Colunas, chaves, índices, tamanho e linhas de cada tabela.'
  },
  {
    icon: <ShareIcon />,
    title: 'Relacionamentos',
    text: 'Um mapa das chaves estrangeiras entre as tabelas.'
  }
];

interface EmptyWorkspaceProps {
  onCreate: () => void;
  canCreate: boolean;
  /** O projeto já tem id no spock.yaml; sem ele o cadastro fica bloqueado até aplicar o Harness. */
  projectReady: boolean;
}

/**
 * O projeto ainda não tem banco. Diz o que se ganha ao ligar um, em que etapa a pessoa está e por que o cadastro pode
 * estar bloqueado (uma etapa pendente, não um erro), com a ação que leva à próxima.
 */
export function EmptyWorkspace({ onCreate, canCreate, projectReady }: EmptyWorkspaceProps) {
  const navigate = useNavigate();
  const step = projectReady ? 2 : 1;

  return (
    <div className={styles.empty}>
      <div className={styles.hero}>
        <span className={styles.icon} aria-hidden="true">
          <DatabaseIcon />
        </span>
        <h2 className={styles.title}>Nenhum banco ligado a este projeto</h2>
        <p className={styles.lead}>
          Ligue um banco de leitura para explorar o esquema, consultar os dados e entregar o mesmo acesso à sua IDE.
        </p>
      </div>

      <section className={styles.progress} aria-label={`Etapa ${step} de 2`}>
        <ol className={styles.steps}>
          <li className={styles.step} data-state={projectReady ? 'done' : 'current'}>
            <span className={styles.marker} aria-hidden="true">
              {projectReady ? <CheckCircleIcon fontSize="inherit" /> : '1'}
            </span>
            <span className={styles.stepBody}>
              <span className={styles.stepTitle}>
                Identidade do projeto
                <span className={styles.stepState}>{projectReady ? 'Concluída' : 'Pendente'}</span>
              </span>
              <span className={styles.stepText}>
                {projectReady
                  ? 'O id do projeto já está no spock.yaml.'
                  : 'Aplique o Harness para gravar o id no spock.yaml. É ele que separa os bancos de cada projeto neste computador.'}
              </span>
            </span>
          </li>
          <li className={styles.step} data-state={projectReady ? 'current' : 'next'}>
            <span className={styles.marker} aria-hidden="true">
              2
            </span>
            <span className={styles.stepBody}>
              <span className={styles.stepTitle}>
                Ligar o banco
                <span className={styles.stepState}>{projectReady ? 'Próxima' : 'Bloqueada'}</span>
              </span>
              <span className={styles.stepText}>
                {projectReady
                  ? 'Informe o endereço e a senha; a senha vai para o cofre do sistema.'
                  : 'Disponível depois da etapa 1. Não é um erro: o cadastro só abre com o projeto identificado.'}
              </span>
            </span>
          </li>
        </ol>

        <div className={styles.action}>
          {projectReady ? (
            <Button
              type="button"
              variant="contained"
              startIcon={<PlusIcon fontSize="small" aria-hidden="true" />}
              disabled={!canCreate}
              onClick={onCreate}
            >
              Novo banco
            </Button>
          ) : (
            <Button
              type="button"
              variant="contained"
              endIcon={<ArrowRightIcon fontSize="small" aria-hidden="true" />}
              onClick={() => navigate(pathTo('configure'))}
            >
              Configurar projeto
            </Button>
          )}
        </div>
      </section>

      <ul className={styles.capabilities} aria-label="O que você pode fazer com um banco ligado">
        {CAPABILITIES.map((item) => (
          <li key={item.title} className={styles.capability}>
            <span className={styles.capabilityIcon} aria-hidden="true">
              {item.icon}
            </span>
            <span className={styles.capabilityTitle}>{item.title}</span>
            <span className={styles.capabilityText}>{item.text}</span>
          </li>
        ))}
      </ul>

      <p className={styles.note}>
        <SecureLockIcon fontSize="inherit" aria-hidden="true" />A senha vai para o cofre do sistema. O projeto e o Git
        recebem só a declaração, sem credencial.
      </p>
    </div>
  );
}
