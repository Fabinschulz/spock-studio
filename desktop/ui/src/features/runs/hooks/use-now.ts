import { useEffect, useState } from 'react';

/** O relógio da tela: o tempo decorrido, o "há 5 minutos" e o "hoje" andam sem a pessoa precisar atualizar. */
export function useNow(intervalMs = 30_000): number {
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => {
    const id = window.setInterval(() => setNow(Date.now()), intervalMs);
    return () => window.clearInterval(id);
  }, [intervalMs]);
  return now;
}
