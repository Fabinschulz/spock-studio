import type { PlanDocument, PlanLocator, PlanScenario, PlanStep } from '@/shared/schema';

/**
 * O rascunho do plano que a pessoa edita na tela. Cada função devolve um plano novo: o que o motor guardou nunca é alterado
 * no lugar, e a comparação com ele diz se há o que salvar. Quem confere de verdade é o motor, ao salvar.
 */

export const STEP_KIND_LABELS: Record<string, string> = {
  open: 'Abrir uma página',
  click: 'Clicar',
  fill: 'Digitar',
  select: 'Escolher uma opção',
  check: 'Marcar',
  press: 'Pressionar uma tecla',
  wait_visible: 'Esperar ver um elemento',
  wait_text: 'Esperar um texto',
  wait_url: 'Esperar um endereço',
  wait_response: 'Esperar uma resposta',
  console_clean: 'Esperar o console sem erros',
  request: 'Chamar a API',
  a11y: 'Conferir a acessibilidade'
};

/** As que afirmam algo sobre a aplicação; o motor recusa um cenário que não tem nenhuma. */
const EXPECTATIONS = new Set([
  'wait_visible',
  'wait_text',
  'wait_url',
  'wait_response',
  'console_clean',
  'request',
  'a11y'
]);

export const isExpectation = (kind: string): boolean => EXPECTATIONS.has(kind);

export const STEP_KINDS = Object.keys(STEP_KIND_LABELS);

export const LOCATOR_KINDS = [
  { value: 'role', label: 'Papel e nome (botão, link, campo…)' },
  { value: 'label', label: 'Rótulo do campo' },
  { value: 'testid', label: 'Identificador de teste' }
] as const;

export const LOCATOR_ROLES = [
  'button',
  'link',
  'textbox',
  'checkbox',
  'radio',
  'combobox',
  'listbox',
  'option',
  'heading',
  'tab',
  'menuitem',
  'switch',
  'searchbox',
  'spinbutton',
  'slider',
  'dialog',
  'alert',
  'row',
  'cell',
  'img'
] as const;

export const PRESS_KEYS = [
  'Enter',
  'Tab',
  'Escape',
  'ArrowDown',
  'ArrowUp',
  'ArrowLeft',
  'ArrowRight',
  'Backspace',
  'Delete',
  'Space'
] as const;

export const RESPONSE_METHODS = ['GET', 'HEAD', 'POST', 'PUT', 'PATCH', 'DELETE'] as const;

/** As regras que o motor sabe decidir sobre o retrato de acessibilidade da página; sem escolher uma, vale todas. */
export const A11Y_RULES = [
  { value: 'button-name', label: 'Botão com nome' },
  { value: 'link-name', label: 'Link com nome' },
  { value: 'image-alt', label: 'Imagem com texto alternativo' },
  { value: 'field-name', label: 'Campo com nome' },
  { value: 'heading-name', label: 'Título com texto' },
  { value: 'heading-order', label: 'Níveis de título em sequência' },
  { value: 'landmark-main', label: 'Região principal (main)' },
  { value: 'dialog-name', label: 'Diálogo com nome' },
  { value: 'document-title', label: 'Título da página' }
] as const;

export const a11yRuleLabel = (rule: string): string => A11Y_RULES.find((item) => item.value === rule)?.label ?? rule;

export const SECRET_LABELS: Record<string, string> = { username: 'o usuário de teste', password: 'a senha de teste' };

/** Quais campos cada passo pede, como o validador do motor os exige. */
export interface StepFields {
  target: boolean;
  text: boolean;
  secret: boolean;
  path: boolean;
  status: boolean;
  method: boolean;
  auth: boolean;
  rule: boolean;
}

const NONE: StepFields = {
  target: false,
  text: false,
  secret: false,
  path: false,
  status: false,
  method: false,
  auth: false,
  rule: false
};

export function fieldsOf(kind: string): StepFields {
  switch (kind) {
    case 'open':
    case 'wait_url':
      return { ...NONE, path: true };
    case 'click':
    case 'check':
    case 'wait_visible':
      return { ...NONE, target: true };
    case 'fill':
      return { ...NONE, target: true, text: true, secret: true };
    case 'select':
      return { ...NONE, target: true, text: true };
    case 'press':
    case 'wait_text':
      return { ...NONE, text: true };
    case 'wait_response':
      return { ...NONE, path: true, status: true, method: true };
    case 'request':
      return { ...NONE, path: true, status: true, method: true, auth: true };
    case 'a11y':
      return { ...NONE, rule: true };
    default:
      return NONE;
  }
}

export function describeLocator(locator: PlanLocator): string {
  if (locator.by === 'role') return `${locator.role ?? 'elemento'} "${locator.value}"`;
  if (locator.by === 'label') return `campo com o rótulo "${locator.value}"`;
  return `elemento de teste ${locator.value}`;
}

/** O passo em uma frase, para a pessoa ler o plano sem ler JSON. */
export function describeStep(step: PlanStep): string {
  const target = step.target ? describeLocator(step.target) : 'o elemento';
  switch (step.kind) {
    case 'open':
      return `Abrir ${step.path ?? '/'}`;
    case 'click':
      return `Clicar em ${target}`;
    case 'fill':
      return step.secret
        ? `Digitar ${SECRET_LABELS[step.secret] ?? step.secret} em ${target}`
        : `Digitar "${step.text ?? ''}" em ${target}`;
    case 'select':
      return `Escolher "${step.text ?? ''}" em ${target}`;
    case 'check':
      return `Marcar ${target}`;
    case 'press':
      return `Pressionar ${step.text ?? ''}`;
    case 'wait_visible':
      return `Esperar ver ${target}`;
    case 'wait_text':
      return `Esperar o texto "${step.text ?? ''}"`;
    case 'wait_url':
      return `Esperar o endereço ${step.path ?? ''}`;
    case 'wait_response':
      return `Esperar a resposta ${step.status ?? ''} de ${step.method ?? 'GET'} ${step.path ?? ''}`;
    case 'console_clean':
      return 'Esperar o console sem erros';
    case 'request':
      return describeRequest(step);
    case 'a11y':
      return step.text
        ? `Conferir a regra de acessibilidade "${a11yRuleLabel(step.text)}"`
        : 'Conferir todas as regras de acessibilidade da página';
    default:
      return step.kind;
  }
}

const BODY_MARKERS = ['{{username}}', '{{password}}'];

const usesBodyMarker = (step: PlanStep): boolean => BODY_MARKERS.some((marker) => step.body?.includes(marker));

function describeRequest(step: PlanStep): string {
  const parts = [`Chamar a API ${step.method ?? 'GET'} ${step.path ?? ''} esperando ${step.status ?? ''}`];
  if (step.auth) parts.push('com a credencial de teste na autenticação');
  if (usesBodyMarker(step)) parts.push('com a credencial de teste no corpo');
  if (step.shape && step.shape.length > 0)
    parts.push(`conferindo a forma de ${step.shape.length} caminho(s) da resposta`);
  return parts.join(', ');
}

export function stepsOf(plan: PlanDocument): number {
  return plan.scenarios.reduce((total, scenario) => total + scenario.steps.length, 0);
}

export function writesOf(plan: PlanDocument): { scenarioId: string; title: string; method: string; path: string }[] {
  return plan.scenarios.flatMap((scenario) =>
    scenario.writes.map((write) => ({ scenarioId: scenario.id, title: scenario.title, ...write }))
  );
}

/** O plano usa o usuário ou a senha de teste em algum passo: sem a credencial informada, o cenário fica bloqueado. */
export function usesSecrets(plan: PlanDocument): boolean {
  return plan.scenarios.some((scenario) =>
    scenario.steps.some((step) => step.secret !== null || Boolean(step.auth) || usesBodyMarker(step))
  );
}

export const samePlan = (a: PlanDocument, b: PlanDocument): boolean => JSON.stringify(a) === JSON.stringify(b);

const withScenario = (
  plan: PlanDocument,
  id: string,
  change: (scenario: PlanScenario) => PlanScenario
): PlanDocument => ({
  ...plan,
  scenarios: plan.scenarios.map((scenario) => (scenario.id === id ? change(scenario) : scenario))
});

export const removeScenario = (plan: PlanDocument, id: string): PlanDocument => ({
  ...plan,
  scenarios: plan.scenarios.filter((scenario) => scenario.id !== id)
});

/** O que a pessoa pode dizer sobre o porquê do cenário. Texto em branco tira o campo do plano, em vez de gravar vazio. */
export interface ScenarioMeta {
  objective?: string;
  criticality?: string;
  risk?: string;
  /** Um critério por linha. */
  acceptance?: string;
}

const blankToUndefined = (value: string | undefined): string | undefined => (value?.trim() ? value : undefined);

export const setScenarioMeta = (plan: PlanDocument, id: string, patch: ScenarioMeta): PlanDocument =>
  withScenario(plan, id, (scenario) => {
    const next = { ...scenario };
    if ('objective' in patch) next.objective = blankToUndefined(patch.objective);
    if ('criticality' in patch) next.criticality = blankToUndefined(patch.criticality);
    if ('risk' in patch) next.risk = blankToUndefined(patch.risk);
    if ('acceptance' in patch) {
      const lines = (patch.acceptance ?? '').split('\n').filter((line) => line.trim() !== '');
      next.acceptance = lines.length > 0 ? lines : undefined;
    }
    return next;
  });

/** Uma tela do mapa que o motor consegue abrir como está: o caminho é literal, sem parâmetro nem curinga. */
export const canOpenPath = (path: string | null): path is string =>
  path !== null && /^\/[A-Za-z0-9\-._~/]*$/.test(path);

function slugOf(path: string): string {
  const slug = path
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, '-')
    .replace(/^-+|-+$/g, '')
    .slice(0, 30);
  return slug === '' ? 'inicio' : slug;
}

/**
 * Um cenário de partida para uma tela que mudou e nenhum cenário percorre: abre a tela e espera o console sem erros. É só o ponto de
 * partida do rascunho, e dá ao cenário a origem. A pessoa acrescenta o que a tela precisa afirmar antes de aprovar.
 */
export function addScenarioForPage(plan: PlanDocument, path: string, origin: string): PlanDocument {
  const taken = new Set(plan.scenarios.map((scenario) => scenario.id));
  const base = slugOf(path);
  let id = base;
  for (let n = 2; taken.has(id); n += 1) id = `${base.slice(0, 36)}-${n}`;
  const scenario: PlanScenario = {
    id,
    title: `Abrir ${path}`,
    steps: [
      { kind: 'open', target: null, text: null, secret: null, path, method: null, status: null },
      { kind: 'console_clean', target: null, text: null, secret: null, path: null, method: null, status: null }
    ],
    writes: [],
    origin
  };
  return { ...plan, scenarios: [...plan.scenarios, scenario] };
}

export const retitleScenario = (plan: PlanDocument, id: string, title: string): PlanDocument =>
  withScenario(plan, id, (scenario) => ({ ...scenario, title }));

export const removeStep = (plan: PlanDocument, id: string, index: number): PlanDocument =>
  withScenario(plan, id, (scenario) => ({ ...scenario, steps: scenario.steps.filter((_, at) => at !== index) }));

export function moveStep(plan: PlanDocument, id: string, index: number, direction: -1 | 1): PlanDocument {
  return withScenario(plan, id, (scenario) => {
    const to = index + direction;
    if (to < 0 || to >= scenario.steps.length) return scenario;
    const steps = [...scenario.steps];
    [steps[index], steps[to]] = [steps[to]!, steps[index]!];
    return { ...scenario, steps };
  });
}

export const addStep = (plan: PlanDocument, id: string, step: PlanStep): PlanDocument =>
  withScenario(plan, id, (scenario) => ({ ...scenario, steps: [...scenario.steps, step] }));

/** O que a pessoa preencheu para um passo novo, em texto: o que não é do tipo escolhido sai. */
export interface StepDraft {
  kind: string;
  by: string;
  role: string;
  value: string;
  text: string;
  secret: string;
  path: string;
  status: string;
  method: string;
  auth: string;
  rule: string;
}

export const EMPTY_STEP_DRAFT: StepDraft = {
  kind: 'click',
  by: 'role',
  role: 'button',
  value: '',
  text: '',
  secret: '',
  path: '',
  status: '200',
  method: 'GET',
  auth: '',
  rule: ''
};

export function stepFromDraft(draft: StepDraft): PlanStep {
  const fields = fieldsOf(draft.kind);
  const usesSecret = fields.secret && draft.secret !== '';
  return {
    kind: draft.kind,
    target: fields.target
      ? { by: draft.by, ...(draft.by === 'role' ? { role: draft.role } : {}), value: draft.value.trim() }
      : null,
    text: fields.rule && draft.rule !== '' ? draft.rule : fields.text && !usesSecret ? draft.text : null,
    secret: usesSecret ? draft.secret : null,
    path: fields.path ? draft.path.trim() : null,
    method: fields.method ? draft.method : null,
    status: fields.status ? Number(draft.status) : null,
    ...(fields.auth && draft.auth !== '' ? { auth: draft.auth } : {})
  };
}
