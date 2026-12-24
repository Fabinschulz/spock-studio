"""A expressão que o código escreve no lugar da URL, lida em pedaços: literal, nome de constante e o que é interpolado.

Tudo aqui lê o texto **mascarado** (``knowledge.surface.source``): comentário apagado e cada string trocada por ``"<número>"``, então parêntese,
vírgula e ``?`` só aparecem como código. Nada é avaliado: o que não é soma de literais, nomes e strings interpoladas fica sem pedaços.
"""

from __future__ import annotations

import re

from knowledge.external.records import CONSTANT, LITERAL, MAX_EXPRESSION_CHARS, MAX_PARAM_CHARS, PARAM, Written
from knowledge.surface.source import CSHARP, DART, IDENTIFIER_PATH, Source

_OPEN = "([{"
_CLOSE = ")]}"
_PLACEHOLDER = re.compile(r'"(\d+)"')
# Dart junta strings vizinhas sem operador (``"a" "b"``): é como se quebra uma URL longa em duas linhas.
_ADJACENT = re.compile(r'"\d+"(?:\s*"\d+")+')
# ``Uri.parse(x)``, ``new Uri(x)``, ``new URL(x)``: a URL é o argumento, o resto é só o tipo que o cliente pede.
_WRAPPER = re.compile(r"(?:Uri\s*\.\s*(?:parse|tryParse|encodeFull)|new\s+Ur[il]|new\s+URL|encodeURI)\s*\(")
_URI_SCHEME = re.compile(r"Uri\s*\.\s*(https?)\s*\(")
_DART_NAME = re.compile(r"[A-Za-z_]\w*")


def split_top(text: str, separator: str) -> list[str]:
    """Os pedaços de ``text`` separados por ``separator`` fora de parêntese, colchete e chave."""
    pieces: list[str] = []
    depth = 0
    start = 0
    for index, char in enumerate(text):
        if char in _OPEN:
            depth += 1
        elif char in _CLOSE:
            depth = max(0, depth - 1)
        elif char == separator and depth == 0:
            pieces.append(text[start:index])
            start = index + 1
    pieces.append(text[start:])
    return pieces


def arguments(masked: str, opening: int, closing: int) -> list[tuple[int, str]]:
    """Os argumentos de uma chamada (posição no arquivo e texto), sem os vazios: ``f()`` não tem nenhum."""
    found: list[tuple[int, str]] = []
    position = opening + 1
    for piece in split_top(masked[opening + 1 : closing], ","):
        stripped = piece.strip()
        if stripped:
            found.append((position + len(piece) - len(piece.lstrip()), stripped))
        position += len(piece) + 1
    return found


def alternatives(expression: str) -> list[str]:
    """``cond ? a : b`` vira ``[a, b]``: as duas URLs estão escritas, só a escolha é de execução. Qualquer outra expressão volta sozinha."""
    depth = 0
    for index, char in enumerate(expression):
        if char in _OPEN:
            depth += 1
        elif char in _CLOSE:
            depth = max(0, depth - 1)
        elif char == "?" and depth == 0 and expression[index + 1 : index + 2] not in ("?", ".", "[") and expression[index - 1 : index] != "?":
            rest = expression[index + 1 :]
            branches = split_top(rest, ":")
            if len(branches) >= 2:
                first = branches[0]
                second = rest[len(first) + 1 :]
                return [*alternatives(first.strip()), *alternatives(second.strip())]
    return [expression]


def unwrapped(expression: str, source: Source) -> str | Written:
    """Tira o embrulho de tipo da URL (``Uri.parse``, ``new Uri``); ``Uri.https('servidor', '/caminho')`` já sai escrito, com o servidor na frente."""
    text = expression.strip()
    scheme = _URI_SCHEME.match(text)
    if scheme:
        inner = _inside(text, scheme.end() - 1)
        if inner is not None:
            parts = split_top(inner, ",")
            host = _PLACEHOLDER.fullmatch(parts[0].strip())
            if host and len(parts) >= 2 and not source.literal(host.group(1))[1]:
                path = written(parts[1], source)
                if path.parts is not None:
                    prefix = f"{scheme.group(1)}://{source.literal(host.group(1))[0]}"
                    first_kind, first_text = path.parts[0] if path.parts else (LITERAL, "")
                    glue = "" if first_kind == LITERAL and first_text.startswith("/") else "/"
                    return Written(source.restore(text)[:MAX_EXPRESSION_CHARS], ((LITERAL, prefix + glue), *path.parts))
        return text
    wrapper = _WRAPPER.match(text)
    if wrapper:
        inner = _inside(text, wrapper.end() - 1)
        # A vírgula final de quem formata um argumento por linha não é um segundo argumento.
        pieces = [] if inner is None else [piece for piece in split_top(inner, ",") if piece.strip()]
        if len(pieces) == 1:
            return unwrapped(pieces[0], source)
    return text


def _inside(text: str, opening: int) -> str | None:
    """O miolo do parêntese que abre em ``opening``, se ele fecha no fim de ``text``."""
    depth = 0
    for index in range(opening, len(text)):
        if text[index] in _OPEN:
            depth += 1
        elif text[index] in _CLOSE:
            depth -= 1
            if depth == 0:
                return text[opening + 1 : index] if not text[index + 1 :].strip() else None
    return None


def written(expression: str | Written, source: Source) -> Written:
    """A expressão em pedaços: literais e nomes somados com ``+``, e cada string interpolada aberta nos pedaços dela."""
    if isinstance(expression, Written):
        return expression
    shown = " ".join(source.restore(expression).split())[:MAX_EXPRESSION_CHARS]
    parts: list[tuple[str, str]] = []
    pieces: list[str] = []
    for piece in (part.strip() for part in split_top(expression, "+")):
        pieces.extend(f'"{number}"' for number in _PLACEHOLDER.findall(piece)) if _ADJACENT.fullmatch(piece) else pieces.append(piece)
    for piece in pieces:
        literal = _PLACEHOLDER.fullmatch(piece)
        if literal:
            value, dynamic = source.literal(literal.group(1))
            if not dynamic:
                parts.append((LITERAL, value))
                continue
            opened = interpolated(value, source.flavor)
            if opened is None:
                return Written(shown)
            parts.extend(opened)
        elif IDENTIFIER_PATH.fullmatch(piece) and not piece[0].isdigit():
            parts.append((CONSTANT, piece))
        else:
            return Written(shown)
    return Written(shown, tuple(parts)) if parts else Written(shown)


def interpolated(value: str, flavor: str) -> list[tuple[str, str]] | None:
    """Os pedaços de uma string interpolada, no dialeto do arquivo; ``None`` quando a chave não fecha."""
    if flavor == DART:
        return _dart(value)
    if flavor == CSHARP:
        return _braces(value, "{", doubled=True)
    return _braces(value, "${", doubled=False)


def _braces(value: str, opener: str, doubled: bool) -> list[tuple[str, str]] | None:
    parts: list[tuple[str, str]] = []
    literal: list[str] = []
    index = 0
    while index < len(value):
        if doubled and value.startswith(("{{", "}}"), index):
            literal.append(value[index])
            index += 2
        elif value.startswith(opener, index):
            end = _closing_brace(value, index + len(opener))
            if end is None:
                return None
            _flush(parts, literal)
            inner = value[index + len(opener) : end]
            parts.append((PARAM, _param(_without_format(inner) if doubled else inner)))
            index = end + 1
        else:
            literal.append(value[index])
            index += 1
    _flush(parts, literal)
    return parts


def _dart(value: str) -> list[tuple[str, str]] | None:
    parts: list[tuple[str, str]] = []
    literal: list[str] = []
    index = 0
    while index < len(value):
        char = value[index]
        if char == "\\" and index + 1 < len(value):
            literal.append(value[index + 1])
            index += 2
        elif char == "$" and value.startswith("{", index + 1):
            end = _closing_brace(value, index + 2)
            if end is None:
                return None
            _flush(parts, literal)
            parts.append((PARAM, _param(value[index + 2 : end])))
            index = end + 1
        elif char == "$" and (name := _DART_NAME.match(value, index + 1)):
            _flush(parts, literal)
            parts.append((PARAM, name.group(0)))
            index = name.end()
        else:
            literal.append(char)
            index += 1
    _flush(parts, literal)
    return parts


def _closing_brace(value: str, start: int) -> int | None:
    depth = 1
    for index in range(start, len(value)):
        if value[index] == "{":
            depth += 1
        elif value[index] == "}":
            depth -= 1
            if depth == 0:
                return index
    return None


def _without_format(inner: str) -> str:
    """Em C#, ``{valor:N2}`` e ``{valor,10}`` formatam: o que vale é a expressão. Com ``?`` fica como está (pode ser uma escolha)."""
    if "?" in inner:
        return inner
    return split_top(split_top(inner, ":")[0], ",")[0]


def _flush(parts: list[tuple[str, str]], literal: list[str]) -> None:
    if literal:
        parts.append((LITERAL, "".join(literal)))
        literal.clear()


def _param(expression: str) -> str:
    return "".join(expression.split())[:MAX_PARAM_CHARS]
