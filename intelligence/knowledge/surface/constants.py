"""As constantes de texto que um arquivo define: é com elas que a segunda fase resolve o caminho que outro arquivo escreve pelo nome."""

from __future__ import annotations

import re

from knowledge.surface.records import CONSTANT, MAX_CONSTANT_CHARS, Written
from knowledge.surface.source import Source, as_written, shallow

_CONST = re.compile(r"\bconst\s+(?P<name>\w+)\s*(?::[^=;{]+)?=\s*")
_SCALAR = re.compile(r'"(?P<lit>\d+)"\s*(?:as\s+const\s*)?(?:;|\n|$)')
_PROPERTY = re.compile(r'(?P<key>[A-Za-z_$][\w$]*|"\d+")\s*:\s*(?:"(?P<lit>\d+)"|(?P<open>\{))')


def javascript(source: Source) -> dict[str, str | None]:
    """Textos escritos uma vez no arquivo (``const nome = '/x'`` e os campos de ``const nome = { campo: '/x' }``). O mesmo nome com
    valores diferentes, ou com um valor que não serve de pedaço de rota, fica ``None``."""
    found: dict[str, str | None] = {}

    def keep(name: str, value: str) -> None:
        usable = value if len(value) <= MAX_CONSTANT_CHARS and not any(char.isspace() for char in value) else None
        found[name] = usable if found.get(name, usable) == usable else None

    def walk(source: Source, prefix: str, opening: int) -> None:
        closing = source.pairs.get(opening)
        if closing is None:
            return
        own = shallow(source.masked, source.pairs, opening, closing, "{[")
        for match in _PROPERTY.finditer(own):
            key = match.group("key")
            if key.startswith('"'):
                key = source.literal(key[1:-1])[0]
            if match.group("lit") is not None:
                value, dynamic = source.literal(match.group("lit"))
                if not dynamic:
                    keep(f"{prefix}.{key}", value)
            else:
                walk(source, f"{prefix}.{key}", opening + 1 + match.end() - 1)

    for match in _CONST.finditer(source.masked):
        name, position = match.group("name"), match.end()
        if source.masked[position : position + 1] == "{":
            walk(source, name, position)
            continue
        scalar = _SCALAR.match(source.masked, position)
        if scalar:
            value, dynamic = source.literal(scalar.group("lit"))
            if not dynamic:
                keep(name, value)
    return found


# O sinal no texto cru de que o arquivo define algum texto constante: sem ele (e sem rota) o arquivo de Dart não é mascarado.
DART_SIGN = re.compile(r"\b(?:const|final)\s+(?:String\s+)?\w+\s*=\s*r?['\"]")
_DART_OWNER = re.compile(r"\b(?:class|mixin|extension|enum)\s+(?P<name>\w+)[^{;]*\{")
_DART_CONST = re.compile(r"\b(?:const|final)\s+(?:String\s+)?(?P<name>\w+)\s*=\s*(?P<expr>[^;{}()\[\]]+?)\s*;")
# ``Routes.home = _Paths.home`` e ``_Paths.home = '/home'``: um nome que aponta para outro, até aqui de fundo.
_MAX_ALIAS_DEPTH = 5


def dart(source: Source) -> dict[str, str | None]:
    """Textos constantes de um arquivo de Dart (``const nome = '/x'`` e ``static const nome = '/x'``, este como ``Classe.nome``). Uma constante
    pode ser a soma de outras do mesmo arquivo (as tabelas ``Routes`` e ``_Paths`` das rotas nomeadas): ela é resolvida aqui, porque quem a usa
    em outro arquivo só conhece o nome de fora."""
    owners = [(match.end() - 1, source.pairs.get(match.end() - 1, -1), match.group("name")) for match in _DART_OWNER.finditer(source.masked)]
    declared: dict[str, tuple[str | None, Written] | None] = {}
    for match in _DART_CONST.finditer(source.masked):
        owner = next((name for start, end, name in owners if start < match.start() < end), None)
        parsed = as_written(match.group("expr"), source)
        if parsed.parts is None:
            continue
        name = f"{owner}.{match.group('name')}" if owner else match.group("name")
        entry = (owner, parsed)
        declared[name] = entry if declared.get(name, entry) == entry else None

    def value(name: str, depth: int) -> str | None:
        entry = declared.get(name)
        if entry is None or depth > _MAX_ALIAS_DEPTH:
            return None
        owner, parsed = entry
        text = ""
        for kind, piece in parsed.parts or ():
            if kind == CONSTANT:
                found = value(f"{owner}.{piece}" if owner and f"{owner}.{piece}" in declared else piece, depth + 1)
                if found is None:
                    return None
                text += found
            else:
                text += piece
        return text

    found: dict[str, str | None] = {}
    for name in declared:
        text = value(name, 0)
        if text is not None and len(text) <= MAX_CONSTANT_CHARS and not any(char.isspace() for char in text):
            found[name] = text
        elif declared[name] is None:
            found[name] = None
    return found
