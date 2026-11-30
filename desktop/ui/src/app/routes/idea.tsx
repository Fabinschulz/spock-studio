import { IdeaPage } from '@/features/idea';
import { useProjectSelectionContext } from '@/features/project-selection';
import { tauriEngineClient } from '@/shared/api';
import { useMemo } from 'react';

export default function Idea() {
  const { selected, recents } = useProjectSelectionContext();
  // Os outros projetos que o Spock já conhece: um deles pode servir de referência visual.
  const references = useMemo(
    () => [
      ...new Set(
        recents
          .filter((recent) => recent.available && recent.id !== selected?.recentId)
          .map((recent) => recent.displayName)
      )
    ],
    [recents, selected?.recentId]
  );
  return <IdeaPage client={tauriEngineClient} project={selected} references={references} />;
}
