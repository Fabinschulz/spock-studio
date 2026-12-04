const AREA_KEYS: Record<string, string> = {
  home: 'shell.home',
  project: 'shell.project',
  work: 'shell.work',
  management: 'shell.management',
  connections: 'shell.connections',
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

export function shellLabel(id: string, fallback: string, t: (key: string) => string): string {
  const key = AREA_KEYS[id] ?? ITEM_KEYS[id];
  return key ? t(key) : fallback;
}
