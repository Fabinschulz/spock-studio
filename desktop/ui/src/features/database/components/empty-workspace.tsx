import { AppIcon, EmptyPanel } from '@/shared/components';
import { pathTo } from '@/shared/routing';
import { Button } from '@mariliz/ui-kit';
import { useNavigate } from 'react-router';

import styles from './empty-workspace.module.scss';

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

  return (
    <div className={styles.empty}>
      <EmptyPanel
        icon={<AppIcon name="database" size="inherit" />}
        title="Nenhum banco ligado a este projeto"
        steps={[
          <>
            <strong>Identidade do projeto ({projectReady ? 'concluída' : 'pendente'}).</strong>{' '}
            {projectReady
              ? 'O id do projeto já está no spock.yaml.'
              : 'Aplique o Harness para gravar o id no spock.yaml. É ele que separa os bancos de cada projeto neste computador.'}
          </>,
          <>
            <strong>Ligar o banco ({projectReady ? 'próxima etapa' : 'bloqueada'}).</strong>{' '}
            {projectReady
              ? 'Informe o endereço e a senha; a senha vai para o cofre do sistema.'
              : 'Disponível depois da etapa anterior. Não é um erro: o cadastro só abre com o projeto identificado.'}
          </>,
          <>
            <strong>Explorar.</strong> Consultas SELECT com limite de linhas e plano de execução, estrutura (colunas,
            chaves, índices, tamanho) e um mapa das chaves estrangeiras entre as tabelas.
          </>
        ]}
        actions={
          projectReady ? (
            <Button type="button" variant="contained" disabled={!canCreate} onClick={onCreate}>
              Ligar o primeiro banco
            </Button>
          ) : (
            <Button type="button" variant="contained" onClick={() => void navigate(pathTo('configure'))}>
              Abrir Configurar
            </Button>
          )
        }
      >
        <p>
          Ligue um banco de leitura para explorar o esquema, consultar os dados e entregar o mesmo acesso à sua IDE.
        </p>
        <p className={styles.note}>
          <AppIcon name="secure" size="inherit" />A senha vai para o cofre do sistema. O projeto e o Git recebem só a
          declaração, sem credencial.
        </p>
      </EmptyPanel>
    </div>
  );
}
