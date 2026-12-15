import { useProjectSelectionContext } from '@/features/project-selection';
import { Disclosure, IconAction, InlineNotice, Radio } from '@/shared/components';
import { handoffState, paths } from '@/shared/routing';
import { ArrowUpIcon, Button, CloseIcon, FileIcon, PlugIcon } from '@mariliz/ui-kit';
import {
  useEffect,
  useId,
  useLayoutEffect,
  useRef,
  useState,
  type ChangeEvent,
  type FormEvent,
  type KeyboardEvent,
  type ReactNode
} from 'react';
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
const MAX_ATTACHMENTS = 8;

/** Metadados do arquivo escolhido; o Boot ainda não recebe os bytes. */
export interface ComposerAttachment {
  name: string;
  mediaType?: string | null;
  byteLength?: number | null;
}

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
  /** Refs de anexos para a sessão; sem conteúdo. */
  attachments?: readonly ComposerAttachment[];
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
  /** Sugestões que ficam logo abaixo do campo, antes das opções avançadas e do texto de apoio. */
  suggestions?: ReactNode;
  /** O que já estava escrito quando a tela abriu (o rascunho guardado fora dela). */
  initialText?: string;
  /** Avisa a cada mudança do texto, para o rascunho sobreviver a uma ida à configuração. */
  onTextChange?: (text: string) => void;
  /** O último pedido enviado nesta conversa: um envio igual pede confirmação, para não duplicar sem querer. */
  lastRequestText?: string | null;
}

/** O que o motor confirmou sobre a IA do pedido. Sem confirmação ainda, o chip não aparece: não há o que dizer. */
function modelChipFor(readiness: AskReadiness | undefined): { label: string; tone: 'ok' | 'warn' } | null {
  if (!readiness) return null;
  if (readiness.modelConfigured) return { label: 'Modelo conectado', tone: 'ok' };
  if (readiness.agentInstalled) return { label: 'Agente da IDE', tone: 'ok' };
  if (readiness.modelConfigured === false && readiness.agentInstalled === false) {
    return { label: 'Conectar um modelo', tone: 'warn' };
  }
  return null;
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
  readiness,
  suggestions,
  initialText = '',
  onTextChange,
  lastRequestText = null
}: RequestComposerProps) {
  const hintId = useId();
  const noticeId = useId();
  const attachId = useId();
  const navigate = useNavigate();
  const { selected, pick, busy, unavailableReason } = useProjectSelectionContext();
  const [text, setTextState] = useState(initialText);
  const setText = (next: string) => {
    setTextState(next);
    onTextChange?.(next);
  };
  // Só vale quando a pessoa marca de propósito; com Boot, ausência de escolha = interpretação pura do texto.
  const [chosen, setChosen] = useState<AskKind | null>(null);
  const [attachments, setAttachments] = useState<ComposerAttachment[]>([]);
  const [repeatConfirmed, setRepeatConfirmed] = useState(false);
  const input = useRef<HTMLTextAreaElement>(null);
  const fileInput = useRef<HTMLInputElement>(null);
  const [appliedPrefill, setAppliedPrefill] = useState<number | null>(null);

  // Um preenchimento novo troca o texto na mesma renderização. O tipo do cartão não força o Boot: a pessoa ainda pode
  // só editar e enviar para o reconhecedor.
  if (prefill && prefill.nonce !== appliedPrefill) {
    setAppliedPrefill(prefill.nonce);
    setText(prefill.text);
    setChosen(null);
  }

  // O campo cresce com o texto, até o limite do CSS; depois disso, rola por dentro.
  useLayoutEffect(() => {
    const element = input.current;
    if (!element) return;
    element.style.height = 'auto';
    element.style.height = `${element.scrollHeight}px`;
  }, [text]);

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
  const repeatsLast = lastRequestText !== null && trimmed === lastRequestText.trim();
  const modelChip = modelChipFor(readiness);
  const shortcuts = hasText ? (findShortcuts?.(trimmed).slice(0, MAX_SHORTCUTS) ?? []) : [];

  const onPickFiles = (event: ChangeEvent<HTMLInputElement>) => {
    const files = event.target.files;
    if (!files || files.length === 0) return;
    setAttachments((prev) => {
      const next = [...prev];
      for (const file of Array.from(files)) {
        if (next.length >= MAX_ATTACHMENTS) break;
        if (next.some((item) => item.name === file.name && item.byteLength === file.size)) continue;
        next.push({
          name: file.name,
          mediaType: file.type || null,
          byteLength: file.size
        });
      }
      return next;
    });
    event.target.value = '';
  };

  const submit = async (event?: FormEvent) => {
    event?.preventDefault();
    if (!ready) return;
    // Um envio igual ao último pede uma segunda vez: o primeiro Enter só avisa.
    if (repeatsLast && !repeatConfirmed) {
      setRepeatConfirmed(true);
      return;
    }
    const project = selected ?? (await pick());
    if (!project) return;
    const pending = attachments;
    if (
      onRequest &&
      (await onRequest({
        projectId: project.projectId,
        text: trimmed,
        kind,
        explicit: chosen !== null,
        ...(pending.length > 0 ? { attachments: pending } : {})
      }))
    ) {
      // O pedido segue na conversa: o campo fica livre para a próxima mensagem.
      setAttachments([]);
      setText('');
      setRepeatConfirmed(false);
      return;
    }
    navigate(option.to, { state: handoffState(trimmed) });
  };

  const onKeyDown = (event: KeyboardEvent) => {
    if (event.key !== 'Enter' || event.shiftKey || event.nativeEvent.isComposing) return;
    event.preventDefault();
    void submit();
  };

  return (
    <form className={styles.composer} aria-label="Pedido" onSubmit={(event) => void submit(event)}>
      <div className={styles.card}>
        {attachments.length > 0 ? (
          <ul className={styles.attachments} aria-label="Anexos do pedido">
            {attachments.map((attachment) => (
              <li key={`${attachment.name}-${attachment.byteLength ?? 0}`}>
                <span className={styles.attachmentName}>
                  <FileIcon fontSize="small" aria-hidden />
                  {attachment.name}
                </span>
                <IconAction
                  label={`Remover ${attachment.name}`}
                  onClick={() =>
                    setAttachments((prev) =>
                      prev.filter(
                        (item) => !(item.name === attachment.name && item.byteLength === attachment.byteLength)
                      )
                    )
                  }
                >
                  <CloseIcon fontSize="small" />
                </IconAction>
              </li>
            ))}
          </ul>
        ) : null}

        <textarea
          ref={input}
          className={styles.field}
          rows={1}
          aria-label="O que você deseja fazer?"
          placeholder="Descreva uma tarefa, investigue um problema ou planeje uma implementação…"
          value={text}
          onChange={(event) => {
            setRepeatConfirmed(false);
            setText(event.target.value);
          }}
          onKeyDown={onKeyDown}
          aria-describedby={notice ? `${hintId} ${noticeId}` : hintId}
        />

        <div className={styles.bar}>
          <div className={styles.tools}>
            {bootPrepares ? (
              <>
                <input
                  id={attachId}
                  ref={fileInput}
                  className={styles.fileInput}
                  type="file"
                  multiple
                  aria-label="Anexar arquivos à conversa"
                  tabIndex={-1}
                  onChange={onPickFiles}
                />
                <IconAction
                  label="Anexar arquivos"
                  disabled={busy || preparing || attachments.length >= MAX_ATTACHMENTS}
                  aria-controls={attachId}
                  onClick={() => fileInput.current?.click()}
                >
                  <FileIcon fontSize="small" />
                </IconAction>
              </>
            ) : null}
            <IconAction label="Conectar serviços" href={paths.integrations}>
              <PlugIcon fontSize="small" />
            </IconAction>
          </div>
          <div className={styles.end}>
            {modelChip ? (
              <Link to={paths.connectionsModels} className={styles.model} data-tone={modelChip.tone}>
                {modelChip.label}
              </Link>
            ) : null}
            <Button
              type="submit"
              variant="contained"
              size="medium"
              className={styles.send}
              disabled={!ready}
              aria-label="Continuar"
              aria-busy={preparing || undefined}
            >
              <ArrowUpIcon fontSize="small" />
            </Button>
          </div>
        </div>
      </div>

      {repeatsLast ? (
        <div className={styles.notice} role="status">
          <InlineNotice tone="warning">
            Você já enviou este mesmo pedido nesta conversa. Enter de novo envia outra vez; se for outro pedido, edite o
            texto.
          </InlineNotice>
        </div>
      ) : null}

      {suggestions}

      <Disclosure
        className={styles.advanced}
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
              : 'Sem o preparo da Home, o tipo define para qual tela o texto vai.'}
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
                <Button type="button" variant="text" size="small" href={notice.action.to}>
                  {notice.action.label}
                </Button>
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

      <p id={hintId} className={styles.hint} aria-live="polite">
        {hasText || bootPrepares ? null : `${option.description} `}
        {unavailableReason ?? (selected ? null : 'Ao continuar, você escolhe a pasta do projeto. ')}
        Enter envia; Shift+Enter quebra a linha.
        {attachments.length > 0
          ? ' Anexos ficam como referência na conversa; o Spock ainda não lê o conteúdo dos arquivos.'
          : null}
      </p>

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
