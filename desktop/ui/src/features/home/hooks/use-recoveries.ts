import { useState } from 'react';

/** Boots que recuperam outro: o chip "Retomada" na timeline (não é guardado no contrato da sessão). */
export function useRecoveries(projectId: string | null) {
  const [recoveries, setRecoveries] = useState<Record<string, string>>({});
  const [seenProjectId, setSeenProjectId] = useState(projectId);
  if (projectId !== seenProjectId) {
    setSeenProjectId(projectId);
    setRecoveries({});
  }

  const remember = (bootId: string, recoveredId: string) =>
    setRecoveries((previous) => (previous[bootId] === recoveredId ? previous : { ...previous, [bootId]: recoveredId }));

  return { recoveries, remember };
}
