import { EmptyState } from '@/shared/components';
import { Button } from '@mariliz/ui-kit';

import { useProjectSelectionContext } from '../context/project-selection-context';
import styles from './no-project-state.module.scss';

/** O que as telas do projeto mostram quando não há um aberto: diz o que falta e leva ao seletor de projetos. */
export function NoProjectState() {
  const { setSwitcherOpen } = useProjectSelectionContext();

  return (
    <div className={styles.state}>
      <EmptyState>Nenhum projeto aberto. Escolha um para ver esta tela.</EmptyState>
      <Button type="button" variant="contained" onClick={() => setSwitcherOpen(true)}>
        Abrir um projeto
      </Button>
    </div>
  );
}
