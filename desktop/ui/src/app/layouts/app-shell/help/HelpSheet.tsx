import { Button, Modal } from '@mariliz/ui-kit';

import { useNavigation } from '../use-navigation';
import { shortcutLabel } from '../shortcuts/shortcuts';
import styles from './HelpSheet.module.scss';

interface HelpSheetProps {
  open: boolean;
  onClose: () => void;
  onShowSetup: () => void;
  onShowShortcuts: () => void;
}

/** O mapa do aplicativo em linguagem simples: para que serve cada área, e por onde recomeçar. */
export function HelpSheet({ open, onClose, onShowSetup, onShowShortcuts }: HelpSheetProps) {
  const navigation = useNavigation();
  return (
    <Modal open={open} onClose={onClose} title="Ajuda" closeLabel="Fechar" sizeModal="small">
      <div className={styles.help}>
        <p className={styles.intro}>
          Escolha a área pelo que você quer fazer. Para ir direto a uma tela ou fazer um pedido, use a busca no topo (
          {shortcutLabel('palette')}).
        </p>
        <dl className={styles.areas}>
          {[...navigation.work, navigation.settings].map((area) => (
            <div key={area.id} className={styles.area}>
              <dt>{area.label}</dt>
              <dd>{area.description}</dd>
            </div>
          ))}
        </dl>
        <div className={styles.actions}>
          <Button variant="text" color="inherit" onClick={onShowShortcuts}>
            Ver os atalhos de teclado
          </Button>
          <Button variant="contained" onClick={onShowSetup}>
            Abrir a configuração guiada
          </Button>
        </div>
      </div>
    </Modal>
  );
}
