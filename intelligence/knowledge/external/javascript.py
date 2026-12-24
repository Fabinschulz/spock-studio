"""As chamadas HTTP de um arquivo de TypeScript ou JavaScript: ``fetch``, ``axios`` e as instâncias dele, e os invólucros com método de nome de verbo.

Três formas:

- ``receptor.verbo(url, ...)`` (``api.get('/x')``, ``this.http.post(...)``), quando algo no arquivo diz que o receptor é um cliente (``clients``);
- a função solta: ``fetch(url, opções)``, ``axios(url)`` e ``axios({ url, method })``, e a função de invólucro com ``fetch`` ou ``request`` no nome
  que recebe um caminho escrito (``apiFetch('/x')``);
- ``receptor.request({ url, method })``. Com um literal que não é endereço na frente (``cliente.request('pedido.listar')``) é chamada remota por nome, e não entra.

O verbo vem do nome do método ou do ``method`` escrito nas opções. ``fetch`` e ``axios`` sem ``method`` escrito são ``GET`` por definição das duas APIs;
com as opções vindas de fora o verbo fica sem dado.
"""

from __future__ import annotations

import re

from knowledge.external import clients, expressions, sites
from knowledge.external.records import LITERAL, VERBS, Call
from knowledge.surface.source import Source

# Barato e largo, no texto cru: sem um destes o arquivo não tem o que ler e não é mascarado.
SIGNS = re.compile(r"\.(?:get|post|put|delete|patch|head|request)\b|[Ff]etch|axios|[Rr]equest\w*\s*[<(]|\bky\b")

_METHOD = re.compile(r"(?:\?\.|\.)\s*(get|post|put|delete|patch|head|request)\s*(?:<[^()=;]*>)?\s*\(")
_FUNCTION = re.compile(r"(?<![\w$.])([\w$]+)\s*(?:<[^()=;]*>)?\s*\(")
# As funções cuja assinatura é conhecida: a URL é o primeiro argumento (ou o campo ``url``) e o verbo padrão é ``GET``.
_KNOWN = frozenset({"fetch", "$fetch", "ofetch", "axios", "ky"})
_WRAPPER_WORDS = frozenset({"fetch", "request"})
_GLOBALS = frozenset({"window", "globalThis", "self"})
_FIELD = r'(?<![\w$.]){name}\s*:\s*'
_METHOD_FIELD = re.compile(_FIELD.format(name="method") + r'"(\d+)"')
_URL_FIELD = re.compile(_FIELD.format(name="url"))
_SPREAD = re.compile(r"\.\.\.")
_DEFINED_AFTER = re.compile(r"\s*(?::[^{;=]*)?\{|\s*=>")
_DECLARED_BEFORE = re.compile(r"\bfunction\s*\*?\s*$")


def declare(source: Source, out: list[Call]) -> None:
    known = clients.Clients(source)
    masked = source.masked
    for match in _METHOD.finditer(masked):
        arguments = sites.opened(source, match.end() - 1)
        if not arguments:
            continue
        receiver = sites.receiver_before(masked, match.start())
        name = match.group(1)
        if receiver.split(".")[-1] in _GLOBALS and name != "request":
            continue
        if not known.is_client(receiver) or sites.registers(arguments, source.flavor):
            continue
        if name == "request":
            _configured(source, match.start(1), arguments, name, receiver, out)
        else:
            sites.note(source, match.start(1), arguments[0][0], arguments[0][1], name, receiver, sites.verb_of(name), out)
    for match in _FUNCTION.finditer(masked):
        name = match.group(1)
        if name not in _KNOWN and not clients.words(name) & _WRAPPER_WORDS:
            continue
        opening = match.end() - 1
        arguments = sites.opened(source, opening)
        if not arguments or _defines(masked, match.start(), source.pairs[opening]):
            continue
        if name in _KNOWN:
            if arguments[0][1].startswith("{"):
                _configured(source, match.start(1), arguments, name, "", out)
            else:
                sites.note(source, match.start(1), arguments[0][0], arguments[0][1], name, "", _verb(source, arguments[1:], default="GET"), out)
        elif _path_like(source, arguments[0][1]) and not sites.registers(arguments, source.flavor):
            sites.note(source, match.start(1), arguments[0][0], arguments[0][1], name, "", _verb(source, arguments[1:], default=None), out)


def _configured(source: Source, at: int, arguments: list[tuple[int, str]], called: str, receiver: str, out: list[Call]) -> None:
    """``axios({ url, method })`` e ``cliente.request({ url, method })``. A configuração recebida de fora não diz URL nem verbo: sai sem os dois."""
    position, text = arguments[0]
    if not text.startswith("{"):
        if not sites.names_something_else(source, text):
            sites.note(source, at, position, text, called, receiver, None, out)
        return
    closing = source.pairs.get(position)
    if closing is None:
        return
    fields = expressions.arguments(source.masked, position, closing)
    for field_at, field in fields:
        found = _URL_FIELD.match(field)
        if found:
            sites.note(source, at, field_at + found.end(), field[found.end() :], called, receiver, _verb(source, arguments[:1], default="GET"), out)
            return


def _verb(source: Source, options: list[tuple[int, str]], default: str | None) -> str | None:
    """O verbo escrito em ``{ method: '...' }``. Sem opções vale ``default``; com opções que não se leem inteiras (um nome, um espalhamento) fica sem dado."""
    if not options:
        return default
    position, text = options[0]
    closing = source.pairs.get(position) if text.startswith("{") else None
    if closing is None:
        return None
    own = [field for _, field in expressions.arguments(source.masked, position, closing)]
    for field in own:
        found = _METHOD_FIELD.match(field)
        if found:
            value, dynamic = source.literal(found.group(1))
            return value.upper() if not dynamic and value.upper() in VERBS else None
    if any(_SPREAD.match(field) or re.match(r"method\b", field) for field in own):
        return None
    return default


def _path_like(source: Source, expression: str) -> bool:
    """A função de invólucro só conta com um caminho escrito na frente: ``apiFetch('/x')`` sim, ``fetchUser(id)`` não."""
    found = expressions.written(expression, source)
    if not found.parts:
        return False
    kind, text = found.parts[0]
    if kind == LITERAL:
        return text.startswith(("/", "http://", "https://"))
    return len(found.parts) > 1 and found.parts[1][0] == LITERAL and found.parts[1][1].startswith("/")


def _defines(masked: str, start: int, closing: int) -> bool:
    """``function fetch(url) {`` e ``request<T>(url: string): Promise<T> {`` declaram a função; não a chamam."""
    return _DECLARED_BEFORE.search(masked[max(0, start - 20) : start]) is not None or _DEFINED_AFTER.match(masked, closing + 1) is not None
