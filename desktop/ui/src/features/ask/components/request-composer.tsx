import { useProjectSelectionContext } from '@/features/project-selection';
import { ActionMenu, AppIcon, ComposerField, IconAction, InlineNotice } from '@/shared/components';
import { handoffState, paths } from '@/shared/routing';
import { Button } from '@mariliz/ui-kit';
import {
  useEffect,
  useId,
  useRef,
  useState,
  type ChangeEvent,
  type FormEvent,
  type KeyboardEvent,
  type ReactNode
} from 'react';
import { Link, useNavigate } from 'react-router';

import { ASK_KINDS, ASK_OPTIONS, askNotice, suggestAskKind, type AskKind, type AskReadiness } from '../domain/intent';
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
  /**
   * Pede ao motor para parar o pedido em preparo; falso quando não havia o que parar (já estava terminando). Com ele, o botão
   * de enviar vira o de parar enquanto `busy`. Quem muda a conversa é a resposta do próprio pedido, que chega parada.
   */
  onStop?: () => Promise<boolean>;
  /** Avisos do contexto (sem modelo, sem projeto) logo acima do campo, onde a pessoa está olhando. */
  notices?: ReactNode;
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
  lastRequestText = null,
  onStop,
  notices
}: RequestComposerProps) {
  const hintId = useId();
  const noticeId = useId();
  const attachId = useId();
  const navigate = useNavigate();
  const { selected, pick, busy, unavailableReason } = useProjectSelectionContext();
  const [text, setTextState] = useState(initialText);
  // O rascunho guardado do projeto pode chegar depois de a tela abrir (o projeto é reaberto em seguida); campo em branco o adota,
  // campo com texto da pessoa não é sobrescrito.
  const [seenInitialText, setSeenInitialText] = useState(initialText);
  if (initialText !== seenInitialText) {
    setSeenInitialText(initialText);
    if (text === '') setTextState(initialText);
  }
  const setText = (next: string) => {
    setTextState(next);
    onTextChange?.(next);
  };
  // Só vale quando a pessoa marca de propósito; com Boot, ausência de escolha = interpretação pura do texto.
  const [chosen, setChosen] = useState<AskKind | null>(null);
  const [attachments, setAttachments] = useState<ComposerAttachment[]>([]);
  const [repeatConfirmed, setRepeatConfirmed] = useState(false);
  const input = useRef<HTMLTextAreaElement | null>(null);
  const fileInput = useRef<HTMLInputElement>(null);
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
  const stoppable = preparing && onStop !== undefined;
  const [stopPhase, setStopPhase] = useState<'idle' | 'stopping' | 'missed'>('idle');
  const [stopFor, setStopFor] = useState(preparing);
  // Cada pedido começa sem tentativa de parar: o estado do anterior não vaza para o próximo.
  if (stopFor !== preparing) {
    setStopFor(preparing);
    if (preparing) setStopPhase('idle');
  }
  const stop = async () => {
    if (!onStop) return;
    setStopPhase('stopping');
    setStopPhase((await onStop()) ? 'stopping' : 'missed');
  };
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

  const kindItems = ASK_KINDS.map((entry) => ({
    id: entry,
    label: ASK_OPTIONS[entry].label,
    checked: chosen === entry,
    onSelect: () => setChosen(entry)
  }));

  return (
    <form className={styles.composer} aria-label="Pedido" onSubmit={(event) => void submit(event)}>
      {notices}
      <div className={styles.card}>
        {attachments.length > 0 ? (
          <ul className={styles.attachments} aria-label="Anexos do pedido">
            {attachments.map((attachment) => (
              <li key={`${attachment.name}-${attachment.byteLength ?? 0}`}>
                <span className={styles.attachmentName}>
                  <AppIcon name="attach" size="sm" />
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
                  <AppIcon name="close" size="sm" />
                </IconAction>
              </li>
            ))}
          </ul>
        ) : null}

        <ComposerField
          inputRef={input}
          label="O que você deseja fazer?"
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
                  <AppIcon name="attach" />
                </IconAction>
              </>
            ) : null}
            <ActionMenu label="Tipo de atividade" icon="mode" items={kindItems} />
            {chosen ? (
              <span className={styles.kindChip}>
                {ASK_OPTIONS[chosen].label}
                <IconAction label="Deixar o Spock interpretar" onClick={() => setChosen(null)}>
                  <AppIcon name="close" size="sm" />
                </IconAction>
              </span>
            ) : null}
          </div>
          <div className={styles.end}>
            {modelChip ? (
              <Link to={paths.connectionsModels} className={styles.model} data-tone={modelChip.tone}>
                <AppIcon name="model" size="sm" />
                {modelChip.label}
              </Link>
            ) : null}
            {stoppable ? (
              <Button
                type="button"
                variant="contained"
                size="medium"
                className={styles.send}
                aria-label={stopPhase === 'stopping' ? 'Parando' : 'Parar'}
                disabled={stopPhase === 'stopping'}
                onClick={() => void stop()}
              >
                <AppIcon name="stop" size="sm" />
              </Button>
            ) : (
              <Button
                type="submit"
                variant="contained"
                size="medium"
                className={styles.send}
                disabled={!ready}
                aria-label="Enviar"
                aria-busy={preparing || undefined}
              >
                <AppIcon name="send" />
              </Button>
            )}
          </div>
        </div>
      </div>

      {stoppable && stopPhase === 'missed' ? (
        <p className={styles.hint} role="status">
          Não deu para parar: o pedido já estava terminando.
        </p>
      ) : null}

      {repeatsLast ? (
        <div className={styles.notice} role="status">
          <InlineNotice tone="warning">
            Você já enviou este mesmo pedido nesta conversa. Enter de novo envia outra vez; se for outro pedido, edite o
            texto.
          </InlineNotice>
        </div>
      ) : null}

      {suggestions}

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

      <p id={hintId} className={styles.hint} aria-live="polite">
        {unavailableReason ?? (selected ? null : 'Ao enviar, você escolhe a pasta do projeto. ')}
        <span className="visually-hidden">Enter envia; Shift+Enter quebra a linha.</span>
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
