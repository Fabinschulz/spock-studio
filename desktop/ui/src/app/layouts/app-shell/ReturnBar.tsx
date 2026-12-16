import { AppIcon } from '@/shared/components';
import { paths, readReturnTarget, returnDestination, type ReturnTarget } from '@/shared/routing';
import { Button } from '@mariliz/ui-kit';
import { useMemo, useState } from 'react';
import { useLocation, useNavigate } from 'react-router';

import styles from './ReturnBar.module.scss';

/** Esta tela já mostra o próprio "Voltar para…", com o que ela configurou: a barra não repete. */
const HANDLES_OWN_RETURN: readonly string[] = [paths.agentsIde];

const originOf = (target: ReturnTarget): string => target.path ?? paths[target.to];

/**
 * O caminho de volta de quem saiu de uma etapa para configurar algo (um modelo de IA, um serviço). A tela de origem entrega
 * de onde a pessoa veio no estado da navegação; a barra guarda isso enquanto ela circula pela configuração, em qualquer
 * tela, e some ao chegar de volta ou quando a pessoa a dispensa.
 */
export function ReturnBar() {
  const { pathname, state } = useLocation();
  const navigate = useNavigate();
  const incoming = useMemo(() => readReturnTarget(state), [state]);
  const [kept, setKept] = useState<ReturnTarget | null>(null);
  const [seen, setSeen] = useState<ReturnTarget | null>(null);

  // Ajustes de estado durante a renderização, com guarda: guardar a origem que chegou e soltá-la ao voltar a ela.
  if (incoming !== seen) {
    setSeen(incoming);
    if (incoming) setKept(incoming);
  }
  if (kept && pathname === originOf(kept)) setKept(null);

  const target = kept;
  const origin = target ? originOf(target) : null;

  if (!target || pathname === origin || HANDLES_OWN_RETURN.includes(pathname)) return null;

  const back = () => {
    const destination = returnDestination(target);
    setKept(null);
    navigate(destination.path, destination.state ? { state: destination.state } : undefined);
  };

  return (
    <aside className={styles.bar} aria-label="Voltar para onde você estava">
      <Button
        type="button"
        variant="contained"
        size="small"
        startIcon={<AppIcon name="back" size="sm" />}
        onClick={back}
      >
        Voltar para {target.label}
      </Button>
      <Button type="button" variant="text" color="inherit" size="small" onClick={() => setKept(null)}>
        Dispensar
      </Button>
    </aside>
  );
}
