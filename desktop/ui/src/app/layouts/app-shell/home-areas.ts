import type { HomeArea } from '@/features/home';

import { WORK_AREAS } from './navigation';

/** O diretório do Início sai da mesma tabela do menu: uma tela nova aparece nos dois lugares sem mexer em outro arquivo. */
export const homeAreas: readonly HomeArea[] = WORK_AREAS.filter((area) => area.items.length > 0).map((area) => ({
  id: area.id,
  label: area.label,
  description: area.description,
  to: area.to,
  icon: area.icon,
  screens: area.items.flatMap((item) =>
    item.to
      ? [
          {
            id: item.id,
            label: item.label,
            summary: item.summary,
            to: item.to,
            icon: item.icon,
            needsProject: item.needsProject
          }
        ]
      : []
  )
}));
