import { AppIcon } from '@/shared/components';
import type { Discovery } from '@/shared/schema';
import { Checkbox } from '@mariliz/ui-kit';
import styles from '../../components/panels.module.scss';

interface SpecificationFooterProps {
  state: Discovery['specification']['state'];
  updateSpecification: boolean;
  allowReinstall: boolean;
  onUpdateSpecification: (value: boolean) => void;
  onReinstall: (value: boolean) => void;
}

export function SpecificationFooter({
  state,
  updateSpecification,
  allowReinstall,
  onUpdateSpecification,
  onReinstall
}: SpecificationFooterProps) {
  const needsForce = state === 'drifted' || state === 'invalid';

  return (
    <div className={styles.specificationFooter}>
      {state === 'installed' ? (
        <div className={styles.subCard}>
          <span className={styles.subCardIcon} aria-hidden="true">
            <AppIcon name="refresh" size="lg" />
          </span>
          <div className={styles.subCardBody}>
            <Checkbox
              label="Buscar a versão mais recente da estrutura de especificação"
              checked={updateSpecification}
              onChange={(_, value) => onUpdateSpecification(value)}
              description="O plano já propõe a atualização quando a instalada é antiga. Marque para pedir a mais nova ao instalador oficial: usa a rede e só executa com a sua aprovação."
            />
          </div>
        </div>
      ) : null}
      {needsForce ? (
        <div className={styles.choice}>
          <Checkbox
            checked={allowReinstall}
            onChange={(_, value) => onReinstall(value)}
            label="Permitir reinstalar a estrutura de especificação"
            description="Sobrescreve as edições locais. Sem esta permissão, a estrutura de especificação não é alterada."
          />
        </div>
      ) : null}
    </div>
  );
}
