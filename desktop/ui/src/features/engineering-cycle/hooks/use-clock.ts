import { useEffect, useState } from 'react';

/** O relógio de quem mostra "há quanto tempo": atualiza devagar e só com a janela à vista, para não pintar a tela à toa. */
export function useClock(active: boolean, everyMs = 30_000): number {
  const [now, setNow] = useState(() => Date.now());

  useEffect(() => {
    if (!active) return;
    const tick = () => {
      if (!document.hidden) setNow(Date.now());
    };
    const id = window.setInterval(tick, everyMs);
    document.addEventListener('visibilitychange', tick);
    return () => {
      window.clearInterval(id);
      document.removeEventListener('visibilitychange', tick);
    };
  }, [active, everyMs]);

  return now;
}
