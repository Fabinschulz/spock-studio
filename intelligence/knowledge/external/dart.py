"""As chamadas HTTP de um arquivo de Dart: ``dio``, o pacote ``http``, as anotações do Retrofit e o invólucro do projeto.

Três formas:

- ``receptor.verbo(url, ...)`` e ``receptor.verbo(url: ..., ...)``, quando algo no arquivo diz que o receptor é um cliente (``clients``);
- ``receptor.metodo(url: ...)`` com qualquer nome de método, que é como um invólucro próprio costuma ser escrito (``_api.remove(url: '/x')``): o
  argumento nomeado diz que é URL, e o verbo fica sem dado quando o nome não é um verbo;
- ``@GET('/x')`` num arquivo com ``@RestApi`` (Retrofit), em que a anotação é a chamada.

``Uri.parse(...)`` e ``Uri.https(servidor, caminho)`` em volta da URL são abertos (``expressions.unwrapped``).
"""

from __future__ import annotations

import re

from knowledge.external import clients, sites
from knowledge.external.records import VERBS, Call
from knowledge.surface.source import Source

# Barato e largo, no texto cru: sem um destes o arquivo não tem o que ler e não é mascarado.
SIGNS = re.compile(r"\.(?:get|post|put|delete|patch|head|download|request)\b|\b(?:url|uri|endpoint|path)\s*:|@RestApi")

_CALL = re.compile(r"\.\s*(\w+)\s*(?:<[^()=;]*>)?\s*\(")
_NAMED = re.compile(r"(\w+)\s*:\s*")
# O argumento nomeado que diz, sozinho, que o valor é uma URL.
_URL_NAMES = ("url", "uri", "endpoint")
# ``path`` também nomeia arquivo em disco: vale com método de nome de verbo, ou quando o valor escrito é um literal que começa por ``/``.
_PATH = "path"
_LITERAL = re.compile(r'"(\d+)"')
# Métodos de cliente sem nome de verbo cuja URL é o primeiro argumento.
_POSITIONAL = frozenset({"download", "request"})
_RETROFIT = re.compile(r"@(" + "|".join(VERBS) + r')\s*\(\s*("\d+")')


def declare(source: Source, out: list[Call]) -> None:
    known = clients.Clients(source)
    masked = source.masked
    for match in _CALL.finditer(masked):
        name = match.group(1)
        verb = sites.verb_of(name)
        opening = match.end() - 1
        if verb is None and name not in _POSITIONAL and not _mentions_url(masked, opening, source.pairs.get(opening)):
            continue
        arguments = sites.opened(source, opening)
        if not arguments:
            continue
        receiver = sites.receiver_before(masked, match.start())
        if not known.is_client(receiver) or sites.registers(arguments, source.flavor):
            continue
        found = _url(source, arguments, verb is not None, name in _POSITIONAL)
        if found is not None:
            sites.note(source, match.start(1), found[0], found[1], name, receiver, verb, out)
    if "@RestApi" in masked:
        for match in _RETROFIT.finditer(masked):
            sites.note(source, match.start(1), match.start(2), match.group(2), match.group(1), "", match.group(1), out)


def _mentions_url(masked: str, opening: int, closing: int | None) -> bool:
    """Antes de abrir os argumentos de um método qualquer: só vale a pena se algum nome de URL aparece entre os parênteses."""
    return closing is not None and any(name in masked[opening:closing] for name in (*_URL_NAMES, _PATH))


def _url(source: Source, arguments: list[tuple[int, str]], verb: bool, url_first: bool) -> tuple[int, str] | None:
    """
    O argumento que traz a URL, do sinal mais forte para o mais fraco: o nomeado (``url:``); ``path:`` no método de verbo; o primeiro sem nome quando o
    método recebe a URL na frente; e ``path:`` com literal que começa por ``/``.
    """
    named: dict[str, tuple[int, str]] = {}
    for position, text in arguments:
        label = _NAMED.match(text)
        if label:
            named.setdefault(label.group(1), (position + label.end(), text[label.end() :]))
    for name in _URL_NAMES:
        if name in named:
            return named[name]
    if verb and _PATH in named:
        return named[_PATH]
    first_at, first = arguments[0]
    unnamed = _NAMED.match(first) is None
    if unnamed and (verb or (url_first and not sites.names_something_else(source, first))):
        return first_at, first
    return named[_PATH] if _PATH in named and _rooted(source, named[_PATH][1]) else None


def _rooted(source: Source, text: str) -> bool:
    literal = _LITERAL.fullmatch(text.strip())
    return literal is not None and source.literal(literal.group(1))[0].startswith("/")
