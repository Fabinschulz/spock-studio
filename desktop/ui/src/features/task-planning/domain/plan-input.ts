import type { OpenWorkItem } from '@/shared/schema';

/** A tarefa como `planning.analyze` a lê. Só o que o tracker já informou: nada é completado pela tela. */
export interface PlanInputItem {
  key: string;
  title: string;
  type: string;
  priority: string;
  status: string;
  statusCategory: string;
  text: string;
  labels: string[];
  components: string[];
  parentKey?: string;
  subtasks: string[];
  links: { type: string; direction: 'inward' | 'outward'; key: string; status?: string }[];
  criteria: string[];
}

// O motor recusa texto maior que o teto em vez de cortar: um título ou nome longo demais não pode derrubar o plano inteiro.
const clip = (text: string, max: number) => (text.length > max ? text.slice(0, max) : text);

const criteriaLines = (text: string | null | undefined): string[] =>
  (text ?? '')
    .split(/\r?\n/)
    .map((line) => line.replace(/^\s*(?:[-*•]|\d+[.)])\s*/, '').trim())
    .filter((line) => line.length > 0);

/**
 * Monta a entrada do plano a partir do item aberto. `blockedBy` entra como vínculo "bloqueado por" quando a lista de vínculos não o
 * trouxe (o Jira por MCP entrega só um dos dois), porque é a dependência aberta que o motor precisa ver.
 */
export function planInputOf(item: OpenWorkItem): PlanInputItem {
  const links = (item.links ?? []).map((link) => ({
    type: link.type,
    direction: link.direction,
    key: link.key,
    ...(link.status ? { status: link.status } : {})
  }));
  for (const key of item.blockedBy ?? []) {
    const declared = links.some((link) => link.key === key && link.direction === 'inward' && /block/i.test(link.type));
    if (!declared) links.push({ type: 'Blocks', direction: 'inward', key });
  }
  return {
    key: item.key,
    title: clip(item.title, 300),
    type: clip(item.type, 100),
    priority: clip(item.priority ?? '', 100),
    status: clip(item.status, 100),
    statusCategory: clip(item.statusCategory, 100),
    text: item.description ?? '',
    labels: (item.labels ?? []).slice(0, 50),
    components: (item.components ?? []).slice(0, 50),
    ...(item.parentKey ? { parentKey: item.parentKey } : {}),
    subtasks: (item.subtasks ?? []).slice(0, 50),
    links: links.slice(0, 50),
    criteria: criteriaLines(item.criteria).slice(0, 50)
  };
}
