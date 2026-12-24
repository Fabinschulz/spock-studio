"""O texto de um arquivo pronto para ser lido: sem comentário, com cada string trocada por um número, e as funções de caminho que todo leitor usa.

Mascarar só apaga comentário e troca string por ``"<número>"``: as posições de linha continuam as do arquivo, e um ``path:`` escrito dentro de um
texto ou de um comentário não vira rota.
"""

from __future__ import annotations

import re
from bisect import bisect_right

from knowledge import dart_lexer
from knowledge.surface.records import CONSTANT, LITERAL, Written

JS = "js"
CSHARP = "csharp"
DART = "dart"

_JS_TOKEN = re.compile(r"""//[^\n]*|/\*[\s\S]*?\*/|`(?:\\.|[^`\\])*`|"(?:\\.|[^"\\\n])*"|'(?:\\.|[^'\\\n])*'""")
_CS_TOKEN = re.compile(r'''//[^\n]*|/\*[\s\S]*?\*/|"""[\s\S]*?"""|[$@]{1,2}"(?:""|[^"])*"|"(?:\\.|[^"\\\n])*"|'(?:\\.|[^'\\\n])*\'''')
# Em Dart, ``$nome`` e ``${...}`` dentro de uma string que não é crua: o valor só existe em execução.
_DART_INTERPOLATION = re.compile(r"(?<!\\)\$[{\w]")
PLACEHOLDER = re.compile(r'"(\d+)"')
IDENTIFIER_PATH = re.compile(r"[\w$]+(?:\.[\w$]+)*")


class Source:
    def __init__(self, path: str, text: str, flavor: str) -> None:
        self.path = path
        self.flavor = flavor
        self.lines = text.splitlines()
        self.strings: list[tuple[str, bool]] = []
        self.masked = self._mask(text)
        self.pairs = matching_pairs(self.masked)
        self._breaks = [index for index, char in enumerate(self.masked) if char == "\n"]

    def _mask(self, text: str) -> str:
        if self.flavor == DART:
            return self._mask_dart(text)
        pattern = _JS_TOKEN if self.flavor == JS else _CS_TOKEN

        def replace(match: re.Match) -> str:
            found = match.group(0)
            if found.startswith(("//", "/*")):
                return re.sub(r"[^\n]", " ", found)
            self.strings.append(_literal(found))
            return f'"{len(self.strings) - 1}"' + "\n" * found.count("\n")

        return pattern.sub(replace, text)

    def _mask_dart(self, text: str) -> str:
        """Dart não cabe numa expressão regular: o comentário de bloco aninha e a interpolação de uma string pode ter outra string dentro."""
        out: list[str] = []
        size = len(text)
        i = 0
        while i < size:
            char = text[i]
            if text.startswith("//", i):
                end = text.find("\n", i)
                end = size if end < 0 else end
                out.append(" " * (end - i))
            elif text.startswith("/*", i):
                end = dart_lexer.skip_block(text, i)
                out.append(re.sub(r"[^\n]", " ", text[i:end]))
            elif char in "'\"" or (char == "r" and text[i + 1 : i + 2] in ("'", '"') and not dart_lexer.word_before(text, i)):
                raw = char == "r"
                value, end = dart_lexer.read_string(text, i + 1 if raw else i, raw)
                self.strings.append((value, not raw and _DART_INTERPOLATION.search(value) is not None))
                out.append(f'"{len(self.strings) - 1}"' + "\n" * text.count("\n", i, end))
            else:
                out.append(char)
                end = i + 1
            i = end
        return "".join(out)

    def line_of(self, position: int) -> int:
        return bisect_right(self._breaks, position - 1) + 1

    def evidence(self, line: int) -> str:
        return self.lines[line - 1].strip()[:160] if 0 < line <= len(self.lines) else ""

    def literal(self, number: str) -> tuple[str, bool]:
        return self.strings[int(number)]

    def restore(self, expression: str) -> str:
        return PLACEHOLDER.sub(
            lambda match: self.strings[int(match.group(1))][0] if int(match.group(1)) < len(self.strings) else "", expression
        ).strip()


_last: tuple[str, str, str, Source] | None = None


def shared_source(path: str, text: str, flavor: str) -> Source:
    """
    O texto mascarado de um arquivo, guardando só o último. As camadas de extração leem o mesmo arquivo uma depois da outra (pontos de entrada e
    bordas), e mascarar é o que custa: a segunda reaproveita o que a primeira montou. Vale pelo mesmo objeto de texto, nunca por texto igual.
    """
    global _last
    held = _last
    if held is not None and held[1] is text and held[0] == path and held[2] == flavor:
        return held[3]
    source = Source(path, text, flavor)
    _last = (path, text, flavor, source)
    return source


def _literal(raw: str) -> tuple[str, bool]:
    """O valor da string escrita e se ele tem trecho montado em tempo de execução (``${}`` ou ``{}`` interpolado)."""
    if raw.startswith('"""'):
        return raw[3:-3], False
    interpolated = raw.startswith("$")
    verbatim = "@" in raw[:2]
    quote = raw.index(raw.lstrip("$@")[0])
    value = raw[quote + 1 : -1]
    if verbatim:
        value = value.replace('""', '"')
    dynamic = ("${" in value) if raw[quote] == "`" else (interpolated and "{" in value)
    return value, dynamic


def matching_pairs(masked: str) -> dict[int, int]:
    opening = {")": "(", "]": "[", "}": "{"}
    stack: list[int] = []
    found: dict[int, int] = {}
    for index, char in enumerate(masked):
        if char in "([{":
            stack.append(index)
        elif char in opening and stack and masked[stack[-1]] == opening[char]:
            found[stack.pop()] = index
    return found


def shallow(masked: str, pairs: dict[int, int], start: int, end: int, blank: str) -> str:
    """O texto entre ``start`` e ``end`` com o miolo dos blocos de ``blank`` apagado; as posições continuam as mesmas."""
    out: list[str] = []
    index = start + 1
    while index < end:
        char = masked[index]
        close = pairs.get(index)
        if char in blank and close is not None and close < end:
            out.append(char)
            out.extend(c if c == "\n" else " " for c in masked[index + 1 : close])
            out.append(masked[close])
            index = close + 1
        else:
            out.append(char)
            index += 1
    return "".join(out)


def normalize(path: str) -> str:
    cleaned = re.sub(r"/{2,}", "/", "/" + path.strip().lstrip("~"))
    cleaned = cleaned.replace("/~/", "/")
    return cleaned.rstrip("/") or "/"


def join(prefix: str, part: str) -> str:
    if part.startswith("/"):
        return normalize(part)
    return normalize(f"{prefix}/{part}")


def append(prefix: str, part: str) -> str:
    """O pedaço sempre continua o prefixo, mesmo começando com ``/`` (o grupo da Minimal API, o ``children`` do GetX)."""
    return normalize(f"{prefix}/{part}")


def as_written(expression: str, source: Source) -> Written:
    """A expressão do código (literais somados a nomes de constante) em pedaços; o que não é isso fica sem pedaços, só com o texto."""
    text = source.restore(expression)
    parts: list[tuple[str, str]] = []
    for piece in (part.strip() for part in expression.split("+")):
        literal = re.fullmatch(r'"(\d+)"', piece)
        if literal:
            value, dynamic = source.literal(literal.group(1))
            if dynamic:
                return Written(text)
            parts.append((LITERAL, value))
        elif IDENTIFIER_PATH.fullmatch(piece):
            parts.append((CONSTANT, piece))
        else:
            return Written(text)
    return Written(text, tuple(parts))
