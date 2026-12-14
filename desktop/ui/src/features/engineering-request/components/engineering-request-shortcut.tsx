import { pathTo } from '@/shared/routing';
import { Button } from '@mariliz/ui-kit';

import styles from './engineering-request-shortcut.module.scss';

/** Uma linha discreta, não um aviso: é uma saída para outro caminho, não algo que a pessoa precise resolver aqui. */
export function EngineeringRequestShortcut() {
  return (
    <p className={styles.text}>
      Só quer analisar objetivo, evidências ou impacto, sem mudar a configuração de IA do projeto?{' '}
      <Button type="button" variant="text" size="small" href={pathTo('engineeringRequest')}>
        Abrir pedido de engenharia
      </Button>
    </p>
  );
}
