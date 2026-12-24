"""A segunda fase da leitura das bordas: resolve cada URL escrita com as constantes do projeto e a separa em servidor, caminho e o que é de execução.

Regras, todas sobre o que está escrito:

- **Constante:** vale primeiro a do próprio arquivo (é a que o código dele enxerga), depois a do projeto, que só tem valor quando o nome é único.
- **Query:** tudo depois de ``?`` ou ``#`` sai. A borda é o verbo e o caminho.
- **Parâmetro:** o que é interpolado dentro do caminho (``/a/${id}``) e o nome somado que não é constante (``'/a/' + id``) ficam entre chaves, com o
  nome escrito. O caminho continua conhecido: é o contrato que o servidor expõe.
- **Base de execução:** quando a URL começa por um pedaço de execução e continua com ``/...`` (``${base}/a``), o caminho é o resto, ``partial`` avisa que
  ele pode estar incompleto e ``base`` guarda o que foi escrito.
- **URL absoluta:** ``http://servidor/caminho`` sai com ``host``.
- **Não resolvido:** o que não tem um literal começando o caminho (um nome recebido de fora, uma chamada de função). Sai com a expressão escrita.
"""

from __future__ import annotations

import re
from collections.abc import Iterable, Mapping

from knowledge.external.records import CONSTANT, LITERAL, MAX_EXPRESSION_CHARS, MAX_KEY_CHARS, PARAM, Call, ExternalCall, FileCalls, Written
from knowledge.surface.source import IDENTIFIER_PATH

# Marcam, dentro do texto montado, onde começa e termina o nome de um parâmetro: nenhum dos dois aparece num caminho escrito.
_OPEN, _CLOSE = "\x01", "\x02"
_MARKED = re.compile(_OPEN + "([^" + _CLOSE + "]*)" + _CLOSE)
_ABSOLUTE = re.compile(r"(https?)://", re.IGNORECASE)
_BRACED = re.compile(r"\{[^{}]*\}")
_UNSAFE_IN_A_NAME = re.compile(r"[/{}?#]")


def linked(files: Iterable[FileCalls], constants: Mapping[str, Mapping[str, str | None]]) -> list[tuple[str, ExternalCall]]:
    """Cada chamada de cada arquivo, resolvida, com a chave dela dentro do arquivo (``keys``). ``constants`` são as constantes de texto que cada arquivo define."""
    shared = merge_constants(constants.values())
    items: list[tuple[str, ExternalCall]] = []
    for found in files:
        own = constants.get(found.path, {})
        for key, call in zip(keys(found.calls), found.calls, strict=True):
            items.append((key, _item(found.path, call, own, shared)))
    return items


def merge_constants(per_file: Iterable[Mapping[str, str | None]]) -> dict[str, str | None]:
    """As constantes do projeto por nome. O mesmo nome com valores diferentes fica ``None``: de fora do arquivo ninguém sabe qual é."""
    found: dict[str, str | None] = {}
    for constants in per_file:
        for name, value in constants.items():
            found[name] = value if found.get(name, value) == value else None
    return found


def keys(calls: list[Call]) -> list[str]:
    """O nome de cada chamada dentro do arquivo, estável enquanto o que está escrito não muda: o verbo (ou o método chamado) e a URL como foi escrita."""
    return [f"{call.method or call.called} {spelled(call.url)}"[:MAX_KEY_CHARS] for call in calls]


def spelled(url: Written) -> str:
    if url.parts is None:
        return "{" + url.text + "}"
    return "".join(text if kind == LITERAL else "{" + text + "}" for kind, text in url.parts)


def _item(path: str, call: Call, own: Mapping[str, str | None], shared: Mapping[str, str | None]) -> ExternalCall:
    host, route, partial, base = _resolve(call.url, own, shared)
    return ExternalCall(
        file=path, line=call.line, end_line=call.end_line or call.line, called=call.called, receiver=call.receiver, method=call.method,
        host=host, path=route, resolved=route is not None, partial=partial, base=base,
        parameters=len(_BRACED.findall(route)) if route else 0,
        expression=None if route is not None else call.url.text[:MAX_EXPRESSION_CHARS], sites=call.sites,
    )


def _resolve(url: Written, own: Mapping[str, str | None], shared: Mapping[str, str | None]) -> tuple[str | None, str | None, bool, str | None]:
    """``(servidor, caminho, parcial, base)``; o caminho ``None`` quer dizer não resolvido."""
    if url.parts is None:
        return None, None, False, None
    text = ""
    for kind, piece in url.parts:
        value = _constant(piece, own, shared) if kind == CONSTANT or (kind == PARAM and IDENTIFIER_PATH.fullmatch(piece)) else None
        if kind == LITERAL or value is not None:
            text += piece if value is None else value
        else:
            text += _OPEN + piece + _CLOSE
    text = _without_query(text).strip()
    base = None
    if text.startswith(_OPEN):
        end = text.index(_CLOSE)
        base, text = text[1:end], text[end + 1 :]
        if not text.startswith("/"):
            return None, None, False, None
    host = None
    absolute = _ABSOLUTE.match(text)
    if absolute:
        rest = text[absolute.end() :]
        cut = rest.find("/")
        host, text = (rest, "/") if cut < 0 else (rest[:cut], rest[cut:])
        host = _named(host)
        if not host:
            return None, None, False, None
    if not text and host is None:
        return None, None, False, None
    route = _named("/" + text.lstrip("/"))
    route = re.sub(r"/{2,}", "/", route).rstrip("/") or "/"
    if any(char.isspace() for char in route):
        return None, None, False, None
    return host, route, base is not None, base


def _constant(name: str, own: Mapping[str, str | None], shared: Mapping[str, str | None]) -> str | None:
    """O valor de um nome: o do arquivo, ou o do projeto quando o nome tem cara de constante. Um nome solto em minúsculas (``id``, ``url``) é
    variável local em quase todo arquivo, e resolvê-lo por uma constante de outro arquivo trocaria um parâmetro por um texto qualquer."""
    if own.get(name) is not None:
        return own[name]
    return shared.get(name) if "." in name or name.lstrip("_")[:1].isupper() else None


def _without_query(text: str) -> str:
    """Corta em ``?`` ou ``#`` escritos no texto; o que está dentro do nome de um parâmetro não conta."""
    inside = False
    for index, char in enumerate(text):
        if char == _OPEN:
            inside = True
        elif char == _CLOSE:
            inside = False
        elif char in "?#" and not inside:
            return text[:index]
    return text


def _named(text: str) -> str:
    """Os parâmetros marcados, entre chaves. Um nome que estragaria o caminho (com barra, chave ou ``?``) vira ``{expressao}``."""
    return _MARKED.sub(lambda match: "{" + ("expressao" if _UNSAFE_IN_A_NAME.search(match.group(1)) else match.group(1)) + "}", text)
