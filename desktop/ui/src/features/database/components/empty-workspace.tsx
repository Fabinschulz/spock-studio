import { Disclosure } from '@/shared/components';
import { Button, DatabaseIcon, PlusIcon } from '@mariliz/ui-kit';

import styles from './empty-workspace.module.scss';

/** O projeto ainda não tem banco: diz o que se ganha ao ligar um e leva direto ao cadastro. */
export function EmptyWorkspace({ onCreate, canCreate }: { onCreate: () => void; canCreate: boolean }) {
  return (
    <div className={styles.empty}>
      <span className={styles.icon} aria-hidden="true">
        <DatabaseIcon />
      </span>
      <h2 className={styles.title}>Nenhum banco ligado a este projeto</h2>
      <p className={styles.lead}>
        Ligue um banco de leitura para explorar o esquema, consultar os dados e entregar o mesmo acesso à sua IDE.
      </p>
      <Disclosure summary="O que um banco ligado permite">
        <ul className={styles.steps} aria-label="O que você pode fazer com um banco ligado">
          <li>
            <span className={styles.stepTitle}>Consultar</span>
            <span className={styles.stepText}>SELECT com limite de linhas, plano de execução e consultas salvas.</span>
          </li>
          <li>
            <span className={styles.stepTitle}>Entender a estrutura</span>
            <span className={styles.stepText}>Colunas, chaves, índices, tamanho e linhas de cada tabela.</span>
          </li>
          <li>
            <span className={styles.stepTitle}>Ver as relações</span>
            <span className={styles.stepText}>Um mapa das chaves estrangeiras entre as tabelas.</span>
          </li>
        </ul>
      </Disclosure>
      <Button
        type="button"
        variant="contained"
        startIcon={<PlusIcon fontSize="small" />}
        disabled={!canCreate}
        onClick={onCreate}
      >
        Novo banco
      </Button>
      <p className={styles.note}>
        A senha vai para o cofre do sistema. O projeto e o Git recebem só a declaração, sem credencial.
      </p>
    </div>
  );
}
