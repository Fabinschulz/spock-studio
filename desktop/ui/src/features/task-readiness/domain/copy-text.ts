import type { ReadinessQuestion, TaskReadinessView } from '@/shared/schema';

import { ownersLabel } from './labels';

/** Termos que aparecem nas perguntas ou no ticket e que quem não é de tecnologia pode não conhecer. Só entram no texto os que o próprio texto usa. */
const GLOSSARY: ReadonlyArray<{ pattern: RegExp; term: string; meaning: string }> = [
  { pattern: /endpoint/i, term: 'endpoint', meaning: 'o endereço pelo qual um sistema chama outro' },
  { pattern: /migra(ç|c)(ã|a)o|migration/i, term: 'migração', meaning: 'a mudança na estrutura do banco de dados' },
  { pattern: /backfill/i, term: 'backfill', meaning: 'preencher dados antigos com a informação nova' },
  { pattern: /rollback/i, term: 'rollback', meaning: 'desfazer a mudança se algo der errado' },
  { pattern: /contrato/i, term: 'contrato', meaning: 'o formato combinado entre sistemas (campos e erros)' },
  { pattern: /\bAPI\b/i, term: 'API', meaning: 'a forma como um sistema conversa com outro' }
];

const MAX_SUMMARY = 240;

function flat(text: string, max: number): string {
  const one = text.replace(/\s+/g, ' ').trim();
  return one.length <= max ? one : `${one.slice(0, max - 1).trimEnd()}…`;
}

function impactLine(view: TaskReadinessView): string | null {
  const impact = view.round?.impact;
  if (!impact?.hasImpact) return null;
  const reasons = impact.notes
    .filter((note) => note.startsWith('Tem impacto: '))
    .map((note) => note.slice('Tem impacto: '.length).replace(/\.$/, ''));
  if (reasons.length === 0) return null;
  const dependents =
    impact.dependents === null ? '' : ` Arquivos que dependem do que a tarefa toca: ${impact.dependents}.`;
  return `Impacto: ${reasons.join('; ')}.${dependents}`;
}

function glossaryFor(text: string): string | null {
  const used = GLOSSARY.filter((entry) => entry.pattern.test(text));
  return used.length === 0 ? null : `Termos: ${used.map((entry) => `${entry.term} é ${entry.meaning}`).join('; ')}.`;
}

function heading(view: TaskReadinessView): string {
  return `Tarefa ${view.taskKey}${view.title ? `: ${view.title}` : ''}`;
}

function lines(question: ReadinessQuestion, number: number): string[] {
  const follow = question.parentId ? ' (seguimento da resposta anterior)' : '';
  const out = [
    `${number}. ${question.text}${follow}`,
    `   Por que importa: ${question.why}`,
    `   Quem costuma responder: ${ownersLabel(question.owners)}.`
  ];
  if (question.evidence) out.push(`   Trecho da tarefa: "${flat(question.evidence.excerpt, 140)}"`);
  return out;
}

/** O que quem responde precisa para entender o pedido sem abrir o Spock: o que a tarefa pede, por que está parada e o que falta. */
export function openQuestions(view: TaskReadinessView): {
  blocking: ReadinessQuestion[];
  optional: ReadinessQuestion[];
} {
  const open = (view.round?.questions ?? []).filter((question) => question.status === 'open');
  return {
    blocking: open.filter((question) => question.blocking),
    optional: open.filter((question) => !question.blocking)
  };
}

/** As opcionais que a pessoa dispensou, com o motivo que ela escreveu: quem lê o texto copiado vê o que foi deixado de lado e por quê. */
function dismissedLines(view: TaskReadinessView): string[] {
  const dismissed = (view.round?.questions ?? []).filter((question) => question.status === 'dismissed');
  if (dismissed.length === 0) return [];
  const out = ['Perguntas opcionais dispensadas (o motivo foi registrado):', ''];
  dismissed.forEach((question) => {
    const entry = question.answers.findLast((answer) => answer.kind === 'dismiss');
    const who = entry?.who ? ` Quem dispensou: ${flat(entry.who, 80)}.` : '';
    out.push(`- ${question.text}`, `  Motivo: ${entry ? flat(entry.text, 240) : 'Sem dado'}.${who}`, '');
  });
  return out;
}

export function buildContextText(view: TaskReadinessView): string {
  const { blocking, optional } = openQuestions(view);
  const out: string[] = [heading(view)];
  if (view.summary) out.push(`O que a tarefa pede: ${flat(view.summary, MAX_SUMMARY)}`);
  out.push('');
  if (blocking.length > 0) {
    out.push(
      `Situação: impedida. Antes de implementar com segurança, precisamos ${blocking.length === 1 ? 'desta informação' : `destas ${blocking.length} informações`}:`,
      ''
    );
    blocking.forEach((question, index) => out.push(...lines(question, index + 1), ''));
  } else {
    out.push('Situação: nenhuma pergunta obrigatória em aberto.', '');
  }
  if (optional.length > 0) {
    out.push('Perguntas opcionais (ajudam, mas não impedem):', '');
    optional.forEach((question, index) => out.push(...lines(question, blocking.length + index + 1), ''));
  }
  out.push(...dismissedLines(view));
  const impact = impactLine(view);
  if (impact) out.push(impact);
  const body = out.join('\n');
  const glossary = glossaryFor(body);
  return [body.trimEnd(), glossary, 'Pode responder por aqui ou direto na tarefa. Obrigado!']
    .filter(Boolean)
    .join('\n\n');
}

export function buildQuestionText(view: TaskReadinessView, question: ReadinessQuestion): string {
  const out = [
    `${heading(view)}: precisamos de uma informação para seguir.`,
    '',
    `Pergunta: ${question.text}`,
    `Por que importa: ${question.why}`,
    `Quem costuma responder: ${ownersLabel(question.owners)}.`
  ];
  const body = out.join('\n');
  return [body, glossaryFor(body), 'Obrigado!'].filter(Boolean).join('\n\n');
}
