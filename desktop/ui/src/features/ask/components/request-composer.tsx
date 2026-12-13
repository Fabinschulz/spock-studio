import { useProjectSelectionContext } from '@/features/project-selection';
import { Disclosure, InlineNotice, Radio } from '@/shared/components';
import { handoffState } from '@/shared/routing';
import { ArrowRightIcon, Button, TextField } from '@mariliz/ui-kit';
import { useEffect, useId, useRef, useState, type FormEvent, type KeyboardEvent } from 'react';
import { Link, useNavigate } from 'react-router';

import {
  ASK_KINDS,
  ASK_OPTIONS,
  askNextStep,
  askNotice,
  suggestAskKind,
  type AskKind,
  type AskReadiness
} from '../domain/intent';
import styles from './request-composer.module.scss';

const MIN_TEXT = 3;
const MAX_SHORTCUTS = 3;

/** Uma tela que combina com o que a pessoa escreveu: às vezes ela procurava um lugar, não queria abrir um pedido. */
export interface ComposerShortcut {
  id: string;
  label: string;
  hint: string;
  to: string;
}

/** O que a pessoa pediu, já com o projeto: é o que a camada de cima entrega ao Boot. */
export interface ComposerRequest {
  projectId: string;
  text: string;
  kind: AskKind;
  /** A pessoa marcou o tipo de propósito; sem isso, o tipo é só a sugestão feita pelo texto. */
  explicit: boolean;
}

/** Um texto que quem está acima quer pôr na entrada, como o exemplo de um cartão. `nonce` muda a cada clique: o mesmo cartão pode ser clicado de novo. */
export interface ComposerPrefill {
  nonce: number;
  text: string;
  kind: AskKind;
}

interface RequestComposerProps {
  findShortcuts?: (text: string) => readonly ComposerShortcut[];
  /** Preenche a entrada e marca o tipo; a pessoa edita e envia. Nada é enviado por causa disto. */
  prefill?: ComposerPrefill | null;
  /**
   * Quem prepara o pedido antes de a pessoa chegar à tela (o Boot). Devolve verdadeiro quando assumiu: o composer então não
   * navega. Falso ou ausente: o caminho de sempre, direto para a tela do tipo escolhido.
   */
  onRequest?: (request: ComposerRequest) => Promise<boolean>;
  /** Há um pedido sendo preparado: o Continuar espera, para um duplo Enter não criar dois. */
  busy?: boolean;
  /** O que o motor disse estar pronto. Sem isso, a entrada não avisa nada. */
  readiness?: AskReadiness;
}

/**
 * A pessoa escreve o que quer. Com Boot, o Spock interpreta o texto; o tipo de atividade fica opcional (avançado).
 * Sem Boot, o texto segue para a tela do tipo escolhido ou sugerido.
 */
export function RequestComposer({
  findShortcuts,
  prefill = null,
  onRequest,
  busy: preparing = false,
  readiness
}: RequestComposerProps) {
  const hintId = useId();
  const noticeId = useId();
  const navigate = useNavigate();
  const { selected, pick, busy, unavailableReason } = useProjectSelectionContext();
  const [text, setText] = useState('');
  // Só vale quando a pessoa marca de propósito; com Boot, ausência de escolha = interpretação pura do texto.
  const [chosen, setChosen] = useState<AskKind | null>(null);
  const input = useRef<HTMLInputElement | HTMLTextAreaElement>(null);
  const [appliedPrefill, setAppliedPrefill] = useState<number | null>(null);

  // Um preenchimento novo troca o texto na mesma renderização. O tipo do cartão não força o Boot: a pessoa ainda pode
  // só editar e enviar para o reconhecedor.
  if (prefill && prefill.nonce !== appliedPrefill) {
    setAppliedPrefill(prefill.nonce);
    setText(prefill.text);
    setChosen(null);
  }

  // O foco vai para a entrada com o cursor no fim: a pessoa continua a frase ou troca o assunto.
  useEffect(() => {
    const element = input.current;
    if (!prefill || !element) return;
    element.focus();
    element.setSelectionRange(element.value.length, element.value.length);
  }, [prefill]);

  const trimmed = text.trim();
  const suggested = suggestAskKind(trimmed);
  const kind = chosen ?? suggested;
  const option = ASK_OPTIONS[kind];
  const bootPrepares = onRequest !== undefined;
  const notice = readiness && chosen ? askNotice(chosen, readiness) : null;
  const hasText = trimmed.length >= MIN_TEXT;
  const ready = hasText && !busy && !preparing && !unavailableReason;
  const shortcuts = hasText ? (findShortcuts?.(trimmed).slice(0, MAX_SHORTCUTS) ?? []) : [];

  const submit = async (event?: FormEvent) => {
    event?.preventDefault();
    if (!ready) return;
    const project = selected ?? (await pick());
    if (!project) return;
    if (
      onRequest &&
      (await onRequest({ projectId: project.projectId, text: trimmed, kind, explicit: chosen !== null }))
    )
      return;
    navigate(option.to, { state: handoffState(trimmed) });
  };

  const onKeyDown = (event: KeyboardEvent) => {
    if (event.key !== 'Enter' || event.shiftKey || event.nativeEvent.isComposing) return;
    event.preventDefault();
    void submit();
  };

  return (
    <form className={styles.composer} aria-label="Pedido" onSubmit={(event) => void submit(event)}>
      <TextField
        label="O que você deseja fazer?"
        placeholder="Pergunte, descreva um pedido ou peça uma mudança…"
        multiline
        minRows={2}
        maxRows={8}
        fullWidth
        inputRef={input}
        value={text}
        onChange={(event) => setText(event.target.value)}
        onKeyDown={onKeyDown}
        slotProps={{ htmlInput: { 'aria-describedby': notice ? `${hintId} ${noticeId}` : hintId } }}
      />

      <Disclosure
        summary={
          chosen
            ? `Tipo marcado: ${ASK_OPTIONS[chosen].label}`
            : bootPrepares
              ? 'Avançado: marcar um tipo de atividade (opcional)'
              : 'Escolher o tipo de atividade'
        }
      >
        <fieldset className={styles.kinds}>
          <legend className={styles.legend}>Tipo de atividade</legend>
          <p className={styles.kindsHint}>
            {bootPrepares
              ? 'O Spock já entende o pedido pelo texto. Marque um tipo só se quiser forçar o caminho.'
              : 'Sem o preparo do Início, o tipo define para qual tela o texto vai.'}
          </p>
          {ASK_KINDS.map((entry) => (
            <Radio
              key={entry}
              name="tipo-de-atividade"
              value={entry}
              label={ASK_OPTIONS[entry].label}
              checked={chosen === entry}
              onChange={() => setChosen(entry)}
            />
          ))}
          {chosen ? (
            <Button type="button" variant="text" color="inherit" size="small" onClick={() => setChosen(null)}>
              Deixar o Spock interpretar
            </Button>
          ) : null}
        </fieldset>
      </Disclosure>

      {notice ? (
        <div id={noticeId} className={styles.notice}>
          <InlineNotice tone="warning">
            {notice.text}
            {notice.action ? (
              <>
                {' '}
                <Link to={notice.action.to}>{notice.action.label}</Link>
              </>
            ) : null}
          </InlineNotice>
        </div>
      ) : null}

      {hasText ? (
        <p className={styles.preview} role="status" aria-label="Prévia ao continuar" aria-live="polite">
          <span className={styles.previewLabel}>Ao continuar</span>
          {askNextStep(kind, { preparesOnHome: bootPrepares, kindExplicit: chosen !== null })}
        </p>
      ) : null}

      <div className={styles.footer}>
        <p id={hintId} className={styles.hint} aria-live="polite">
          {hasText
            ? null
            : bootPrepares
              ? 'Escreva o que deseja; o Spock interpreta e prepara o próximo passo. '
              : `${option.description} `}
          {unavailableReason ??
            (selected ? `Projeto: ${selected.displayName}.` : 'Ao continuar, você escolhe a pasta do projeto.')}{' '}
          Enter continua; Shift+Enter quebra a linha.
        </p>
        <Button type="submit" variant="contained" disabled={!ready} endIcon={<ArrowRightIcon fontSize="small" />}>
          Continuar
        </Button>
      </div>

      {shortcuts.length > 0 ? (
        <nav aria-label="Telas relacionadas ao que você escreveu" className={styles.shortcuts}>
          <span className={styles.shortcutsLabel}>Ou vá direto para</span>
          <ul className={styles.shortcutList} role="list">
            {shortcuts.map((shortcut) => (
              <li key={shortcut.id}>
                <Link to={shortcut.to} className={styles.shortcut}>
                  {shortcut.label}
                  <span className={styles.shortcutHint}> · {shortcut.hint}</span>
                </Link>
              </li>
            ))}
          </ul>
        </nav>
      ) : null}
    </form>
  );
}
