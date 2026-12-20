"""A camada de Dart: lê as diretivas ``import``, ``export`` e ``part`` (e ``part of``) do arquivo, sem analisador.

A fase 2 mediu esta leitura contra o analisador do Dart em 636 arquivos de um projeto real: recall 1,0 e precisão 0,9995.
Comentário (de linha e de bloco, que em Dart aninha) e string (simples, tripla, crua, com interpolação) saem antes de procurar a
diretiva, então um ``import 'x';`` escrito dentro de um texto não vira dependência.

Chaves, as mesmas famílias de ``knowledge.structure``:

- ``path:<caminho sem .dart>``: URI relativo (``'a.dart'``, ``'../b/c.dart'``), resolvido contra a pasta do arquivo. Todo arquivo
  oferece o próprio caminho, como em TypeScript e Python.
- ``dart:<caminho sob lib/>``: ``package:<pacote>/<caminho>.dart``. O extrator lê um arquivo só e o nome do pacote está no
  ``pubspec.yaml``, então a ponta e a oferta não podem dizer o pacote na própria chave. A oferta (``lib/a/b.dart`` oferece
  ``dart:a/b``) leva como ``scope`` a pasta do pacote (o que vem antes de ``lib/``); a camada ``dart-package`` faz o
  ``pubspec.yaml`` oferecer ``dartpkg:<nome>`` com a mesma pasta no ``scope``; e quem importa registra em ``scopes`` o
  ``package:<pacote>/<caminho>`` escrito. Quem liga é ``knowledge.graph`` (``_dart``): vale a oferta cuja pasta de pacote tem o
  nome escrito no import. Sem ``pubspec.yaml`` no índice, o ``package:`` não liga a nada, em vez de ligar ao homônimo errado.
- ``dartlib:<nome>``: ``library nome;`` e ``part of nome;``, a forma antiga de ligar um ``part`` ao dono sem URI.

Um arquivo gerado (``.g.dart``, ``.freezed.dart``) tem poucas diretivas (um ``part of``); um registrador de plugins com centenas de
imports cai no corte de ``MAX_EDGES`` que ``knowledge.extract.extract`` aplica ao conjunto.
"""

from __future__ import annotations

import posixpath
import re

from knowledge import structure
from knowledge.structure import IMPORTS, Relations

_EXTENSION = ".dart"
_SCHEME = re.compile(r"^[A-Za-z][A-Za-z0-9+.\-]*:")
# O texto das strings sai trocado por um número entre aspas, e o URI de verdade é lido da lista.
_DIRECTIVE = re.compile(r'(?:^|;)\s*(?:import|export|part)\s+(?:augment\s+)?"(\d+)"((?:\s*if\s*\([^()]*\)\s*"\d+")*)', re.MULTILINE)
_CONFIGURED = re.compile(r'"(\d+)"')
_PART_OF = re.compile(r'(?:^|;)\s*part\s+of\s+(?:"(\d+)"|([\w.]+))\s*;', re.MULTILINE)
_LIBRARY = re.compile(r"(?:^|;)\s*library\s+([\w.]+)\s*;", re.MULTILINE)
_PUBSPEC_NAME = re.compile(r"^name\s*:\s*[\"']?([A-Za-z_]\w*)[\"']?\s*(?:#.*)?$", re.MULTILINE)


class DartExtractor:
    name = "dart"
    # Sobe quando o que ``extract`` devolve muda.
    version = 1
    languages = frozenset({"dart"})

    def extract(self, path: str, text: str) -> Relations:
        relations = Relations()
        plain = path[: -len(_EXTENSION)] if path.lower().endswith(_EXTENSION) else path
        relations.provides.append((f"path:{plain}", ""))
        parts = plain.split("/")
        for index, part in enumerate(parts[:-1]):
            if part == "lib":
                relations.provides.append((f"dart:{'/'.join(parts[index + 1:])}", "/".join(parts[:index])))

        text = text.lstrip("\ufeff")
        code, literals, offsets = _mask(text)
        line_at = structure.line_of(text)
        folder = posixpath.dirname(path)
        for match in _DIRECTIVE.finditer(code):
            for number in (match.group(1), *_CONFIGURED.findall(match.group(2))):
                _link(folder, literals[int(number)], relations, line_at(offsets[int(number)]))
        for match in _PART_OF.finditer(code):
            if match.group(1) is not None:
                _link(folder, literals[int(match.group(1))], relations, line_at(offsets[int(match.group(1))]))
            else:
                relations.edges.append((IMPORTS, f"dartlib:{match.group(2)}"))
        relations.provides.extend((f"dartlib:{name}", "") for name in _LIBRARY.findall(code))

        structure.convention(path, relations)
        relations.provides = list(dict.fromkeys(relations.provides))
        relations.edges = list(dict.fromkeys(relations.edges))
        relations.scopes = list(dict.fromkeys(relations.scopes))
        return relations


class DartPackageExtractor:
    """O ``pubspec.yaml`` diz o nome do pacote que a pasta dele contém: é o que liga ``package:nome/...`` ao arquivo em ``lib/``."""

    name = "dart-package"
    version = 1
    languages = frozenset({"yaml"})

    def extract(self, path: str, text: str) -> Relations:
        relations = Relations()
        if path.rsplit("/", 1)[-1] != "pubspec.yaml":
            return relations
        found = _PUBSPEC_NAME.search(text.lstrip("\ufeff"))
        if found:
            relations.provides.append((f"dartpkg:{found.group(1)}", posixpath.dirname(path)))
        return relations


def _link(folder: str, uri: str, relations: Relations, line: int) -> None:
    uri = uri.strip()
    if uri.startswith("package:"):
        package, _, rest = uri[len("package:"):].partition("/")
        rest = rest.removesuffix(_EXTENSION)
        if package and rest:
            relations.edges.append((IMPORTS, f"dart:{rest}"))
            structure.mark(relations, IMPORTS, f"dart:{rest}", line)
            relations.scopes.append(f"package:{package}/{rest}")
    elif uri and not _SCHEME.match(uri) and not uri.startswith("/"):
        target = posixpath.normpath(posixpath.join(folder, uri))
        if not target.startswith(".."):
            relations.edges.append((IMPORTS, f"path:{target.removesuffix(_EXTENSION)}"))
            structure.mark(relations, IMPORTS, f"path:{target.removesuffix(_EXTENSION)}", line)


def _mask(text: str) -> tuple[str, list[str], list[int]]:
    """O texto sem comentários e com cada string trocada por ``"<número>"``; o conteúdo das strings sai na lista, e o deslocamento
    em que cada uma começa no texto original, na outra (é de onde vem a linha da diretiva)."""
    out: list[str] = []
    literals: list[str] = []
    offsets: list[int] = []
    size = len(text)
    i = 0
    while i < size:
        char = text[i]
        if text.startswith("//", i):
            end = text.find("\n", i)
            i = size if end < 0 else end
            out.append(" ")
        elif text.startswith("/*", i):
            i = _skip_block(text, i)
            out.append(" ")
        elif char in "'\"" or (char == "r" and i + 1 < size and text[i + 1] in "'\"" and not _word_before(text, i)):
            raw = char == "r"
            offsets.append(i)
            value, i = _read_string(text, i + 1 if raw else i, raw)
            literals.append(value)
            out.append(f'"{len(literals) - 1}"')
        else:
            out.append(char)
            i += 1
    return "".join(out), literals, offsets


def _word_before(text: str, index: int) -> bool:
    return index > 0 and (text[index - 1].isalnum() or text[index - 1] in "_$")


def _skip_block(text: str, start: int) -> int:
    """Comentário de bloco: em Dart ele aninha, então ``/* a /* b */ c */`` é um comentário só."""
    depth = 0
    i = start
    while i < len(text):
        if text.startswith("/*", i):
            depth += 1
            i += 2
        elif text.startswith("*/", i):
            depth -= 1
            i += 2
            if depth == 0:
                return i
        else:
            i += 1
    return len(text)


def _read_string(text: str, start: int, raw: bool) -> tuple[str, int]:
    quote = text[start]
    delimiter = quote * 3 if text.startswith(quote * 3, start) else quote
    i = start + len(delimiter)
    begin = i
    while i < len(text):
        if text.startswith(delimiter, i):
            return text[begin:i], i + len(delimiter)
        char = text[i]
        if not raw and char == "\\":
            i += 2
        elif not raw and char == "$" and text.startswith("{", i + 1):
            i = _skip_interpolation(text, i + 2)
        elif char == "\n" and len(delimiter) == 1:
            # String simples não passa de linha: a que ficou aberta termina ali, e o resto do arquivo segue lido.
            return text[begin:i], i
        else:
            i += 1
    return text[begin:], len(text)


def _skip_interpolation(text: str, start: int) -> int:
    """O código dentro de ``${ ... }`` pode ter chaves e outras strings; devolve a posição depois da chave que fecha."""
    depth = 1
    i = start
    while i < len(text) and depth:
        char = text[i]
        if char in "'\"" or (char == "r" and text[i + 1 : i + 2] in ("'", '"') and not _word_before(text, i)):
            raw = char == "r"
            _, i = _read_string(text, i + 1 if raw else i, raw)
            continue
        depth += char == "{"
        depth -= char == "}"
        i += 1
    return i
