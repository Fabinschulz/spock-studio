"""O que os três leitores fazem igual no lugar de uma chamada: achar quem a recebe, abrir os argumentos e anotar a URL escrita."""

from __future__ import annotations

import re

from knowledge.external import expressions
from knowledge.external.clients import Clients, is_function
from knowledge.external.records import LITERAL, VERBS, Call
from knowledge.surface.source import Source

# A cadeia de nomes imediatamente antes do ponto da chamada (``this.http``, ``axiosApi``, ``api!``). Chamada sobre o resultado de outra não tem nome.
_RECEIVER = re.compile(r"((?:[\w$]+\s*(?:\?\.|!\.|\.)\s*)*[\w$]+)\s*[?!]?\s*$")
_LOOK_BACK = 200
_VERB_NAMES = {verb.lower(): verb for verb in VERBS}


def verb_of(name: str) -> str | None:
    return _VERB_NAMES.get(name)


def receiver_before(masked: str, dot: int) -> str:
    found = _RECEIVER.search(masked[max(0, dot - _LOOK_BACK) : dot])
    return "".join(found.group(1).split()) if found else ""


def opened(source: Source, opening: int) -> list[tuple[int, str]] | None:
    """Os argumentos da chamada cujo parêntese abre em ``opening``; ``None`` quando ele não fecha (arquivo cortado)."""
    closing = source.pairs.get(opening)
    return None if closing is None else expressions.arguments(source.masked, opening, closing)


def registers(arguments: list[tuple[int, str]], flavor: str) -> bool:
    """Um caminho seguido de uma função escrita no lugar é registro de rota ou de simulação (``app.get('/x', (req, res) => ...)``)."""
    return any(is_function(text, flavor) for _, text in arguments[1:])


def note(source: Source, at: int, url_at: int, expression: str, called: str, receiver: str, method: str | None, out: list[Call]) -> None:
    """Anota a chamada com a URL como foi escrita; uma escolha entre duas URLs vira duas chamadas no mesmo lugar."""
    line = source.line_of(at)
    for choice in expressions.alternatives(expression):
        url = expressions.written(expressions.unwrapped(choice, source), source)
        out.append(Call(line=line, called=called, url=url, method=method, receiver=receiver, end_line=max(line, source.line_of(url_at))))


__all__ = ["Clients", "note", "opened", "receiver_before", "registers", "verb_of"]


def names_something_else(source: Source, expression: str) -> bool:
    """
    No lugar do endereço de um método sem nome de verbo (``request``, ``download``), um literal que não começa por ``/`` nem por esquema é um nome
    (de método remoto, de fila, de chave) e não um caminho: ``cliente.request('pedido.listar')``. Com verbo no nome o literal relativo continua valendo.
    """
    found = expressions.written(expression, source)
    if not found.parts:
        return False
    kind, text = found.parts[0]
    return kind == LITERAL and not text.startswith(("/", "http://", "https://"))
