const AREA_KEYS: Record<string, string> = {
  home: 'shell.home',
  intelligence: 'shell.intelligence',
  engineering: 'shell.engineering',
  quality: 'shell.quality',
  operations: 'shell.operations',
  management: 'shell.management',
  settings: 'shell.settings'
};

const ITEM_KEYS: Record<string, string> = {
  routines: 'shell.routines',
  runs: 'shell.runs',
  'settings-diagnostics': 'shell.diagnostics',
  'settings-notifications': 'shell.notifications',
  'settings-about': 'shell.about',
  'settings-language': 'shell.language',
  'settings-updates': 'shell.updates'
};

type Translate = (key: string) => string;

// Área e item têm tabelas separadas: o primeiro item de uma área leva o mesmo id dela (ex.: "Resumo do projeto" é
// `project`), e uma busca única o traduziria como o nome da área.
export function areaLabel(id: string, fallback: string, t: Translate): string {
  const key = AREA_KEYS[id];
  return key ? t(key) : fallback;
}

export function itemLabel(id: string, fallback: string, t: Translate): string {
  const key = ITEM_KEYS[id];
  return key ? t(key) : fallback;
}
