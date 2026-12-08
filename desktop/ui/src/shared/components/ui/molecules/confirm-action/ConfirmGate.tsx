import { useEffect, useId, useRef, useState, type ReactNode } from 'react';
import { ConfirmAction } from './ConfirmAction';

interface ConfirmGateProps {
  label: string;
  confirmLabel: string;
  cancelLabel?: string;
  busy?: boolean;
  /** O texto da confirmação: o que acontece se a pessoa seguir. */
  message: ReactNode;
  onConfirm: () => void;
  /** Os botões de antes da confirmação; `ask` os troca por ela. */
  children: (ask: () => void) => ReactNode;
}

const CONTROLS = 'button, a[href], input, select, textarea, [tabindex]';
const OFF = ':disabled, [aria-disabled="true"], [tabindex="-1"]';

/** Onde a confirmação estava na página: os botões voltam entre os mesmos vizinhos. */
interface Place {
  parent: ParentNode;
  before: ChildNode | null;
  after: ChildNode | null;
}

function enabledControls({ parent, before, after }: Place): HTMLElement[] {
  // Um vizinho que saiu da página não marca mais o lugar, e sem ele a busca alcançaria controles de fora.
  if ((before && before.parentNode !== parent) || (after && after.parentNode !== parent)) return [];
  const found: HTMLElement[] = [];
  for (let node = before ? before.nextSibling : parent.firstChild; node && node !== after; node = node.nextSibling) {
    if (!(node instanceof HTMLElement)) continue;
    const controls = [...(node.matches(CONTROLS) ? [node] : []), ...node.querySelectorAll<HTMLElement>(CONTROLS)];
    found.push(...controls.filter((control) => !control.matches(OFF)));
  }
  return found;
}

/**
 * A alternância entre os botões e a confirmação de uma ação que não se desfaz com um clique. A confirmação fecha antes de
 * a ação começar: o `busy` da ação aparece nos botões que voltam, e um erro não deixa a confirmação presa na tela.
 *
 * Os botões saem da página enquanto a confirmação está aberta e voltam como elementos novos, então o retorno de foco do
 * `ConfirmAction` não tem para quem voltar. Quem devolve o foco é este componente: ao botão que abriu, reconhecido pelo
 * lugar na ordem dos controles da página, ou ao primeiro habilitado. Com todos desligados o foco não se move.
 */
export function ConfirmGate({ message, onConfirm, children, ...confirm }: ConfirmGateProps) {
  const [asking, setAsking] = useState(false);
  const [opener, setOpener] = useState(-1);
  const id = useId();
  const place = useRef<Place | null>(null);

  useEffect(() => {
    if (asking || !place.current) return;
    const enabled = enabledControls(place.current);
    place.current = null;
    const same = document.querySelectorAll<HTMLElement>(CONTROLS)[opener];
    (same && enabled.includes(same) ? same : enabled[0])?.focus();
  }, [asking, opener]);

  const ask = () => {
    setOpener([...document.querySelectorAll(CONTROLS)].indexOf(document.activeElement ?? document.body));
    setAsking(true);
  };

  const close = () => {
    const confirmation = document.getElementById(id);
    place.current = confirmation?.parentNode
      ? { parent: confirmation.parentNode, before: confirmation.previousSibling, after: confirmation.nextSibling }
      : null;
    setAsking(false);
  };

  if (!asking) return <>{children(ask)}</>;
  return (
    <ConfirmAction
      {...confirm}
      id={id}
      onConfirm={() => {
        close();
        onConfirm();
      }}
      onCancel={close}
    >
      {message}
    </ConfirmAction>
  );
}
