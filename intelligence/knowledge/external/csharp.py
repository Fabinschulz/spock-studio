"""As chamadas HTTP de um arquivo de C#: os métodos do ``HttpClient`` e a mensagem montada à mão.

Duas formas:

- ``receptor.GetAsync(url, ...)`` e os irmãos (``PostAsJsonAsync``, ``GetFromJsonAsync``, ``GetStringAsync``...), quando algo no arquivo diz que o receptor
  é um cliente (``clients``): o mesmo nome de método existe em cache distribuído e em repositório;
- ``new HttpRequestMessage(HttpMethod.Get, url)``, em que o tipo já diz o que é. O ``SendAsync`` que a envia não é outra chamada.

Também guarda as constantes de texto do arquivo (``const string Nome = "/x"``), que o leitor de superfície não lê em C#.
"""

from __future__ import annotations

import re

from knowledge.external import clients, sites
from knowledge.external.records import MAX_CONSTANT_CHARS, VERBS, Call
from knowledge.surface.source import Source

# Barato e largo, no texto cru: sem um destes o arquivo não tem o que ler e não é mascarado.
SIGNS = re.compile(r"(?:Get|Post|Put|Patch|Delete)\w*Async\b|HttpRequestMessage")

_CALL = re.compile(
    r"\.\s*((Get|Post|Put|Patch|Delete)(?:Async|StringAsync|StreamAsync|ByteArrayAsync|FromJsonAsync|AsJsonAsync|FromJsonAsAsyncEnumerable))\s*(?:<[^()=;]*>)?\s*\("
)
_MESSAGE = re.compile(r"\bnew\s+HttpRequestMessage\s*\(")
_HTTP_METHOD = re.compile(r"HttpMethod\s*\.\s*(\w+)")
_CONST = re.compile(r'\bconst\s+string\s+(\w+)\s*=\s*"(\d+)"\s*;')


def declare(source: Source, out: list[Call]) -> None:
    known = clients.Clients(source)
    masked = source.masked
    for match in _CALL.finditer(masked):
        arguments = sites.opened(source, match.end() - 1)
        if not arguments:
            continue
        receiver = sites.receiver_before(masked, match.start())
        if not known.is_client(receiver) or sites.registers(arguments, source.flavor):
            continue
        sites.note(source, match.start(1), arguments[0][0], arguments[0][1], match.group(1), receiver, match.group(2).upper(), out)
    for match in _MESSAGE.finditer(masked):
        arguments = sites.opened(source, match.end() - 1)
        if not arguments or len(arguments) < 2:
            continue
        verb = _HTTP_METHOD.fullmatch(arguments[0][1])
        method = verb.group(1).upper() if verb and verb.group(1).upper() in VERBS else None
        sites.note(source, match.start(), arguments[1][0], arguments[1][1], "HttpRequestMessage", "", method, out)


def constants(source: Source) -> dict[str, str | None]:
    """As constantes de texto do arquivo, pelo nome solto. O mesmo nome com dois valores, ou um valor que não serve de pedaço de caminho, fica ``None``."""
    found: dict[str, str | None] = {}
    for match in _CONST.finditer(source.masked):
        value, dynamic = source.literal(match.group(2))
        usable = value if not dynamic and len(value) <= MAX_CONSTANT_CHARS and not any(char.isspace() for char in value) else None
        name = match.group(1)
        found[name] = usable if found.get(name, usable) == usable else None
    return found
