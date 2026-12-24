"""Onde fica no índice o que o leitor de superfície tirou de cada arquivo: uma linha de ``index_meta`` por arquivo, na chave ``surface:<caminho>``.

O nó ``entry_point`` e a aresta ``exposes`` (``knowledge.graph_rows``) dizem **que** o arquivo declara um ponto de entrada e em que linha. O que não
cabe nas colunas de ``nodes`` fica aqui: o tipo, o framework, o verbo e o caminho como foi escrito (os pedaços literais e os nomes de constante),
mais as constantes de texto que o arquivo define e as rotas que as telas anotadas dele geram. O caminho só se resolve na consulta (``knowledge.analysis.entry_points``), porque a constante
costuma estar em outro arquivo: é a mesma divisão de ``provides`` e arestas, em que cada arquivo grava só o que é dele e quem liga é a consulta.

Ficar em ``index_meta`` evita subir ``SCHEMA_VERSION``, pelo mesmo motivo de ``knowledge.metrics_rows``: um índice do esquema 12 já tem a tabela, e
subir o esquema refaria todos os índices e recomeçaria a linha do tempo de todo projeto. Uma coluna de atributos em ``nodes`` é a casa natural
quando o esquema subir de qualquer modo. O formato é versionado (``v``): uma linha de formato desconhecido é lida como arquivo sem declaração,
nunca como erro. O trecho do código não é gravado: a evidência é a linha e o hash que a aresta já guarda.
"""

from __future__ import annotations

import json
import sqlite3

from knowledge.surface import CONSTANT, LITERAL, Declaration, FileSurface, Written

PREFIX = "surface:"
# ``;`` é o caractere seguinte a ``:``: a faixa de chaves que começam com o prefixo, por índice, sem ``LIKE``.
_AFTER_PREFIX = "surface;"
FORMAT = 1


def key(path: str) -> str:
    return PREFIX + path


def encode(found: FileSurface) -> str:
    row: dict = {"v": FORMAT}
    if found.declarations:
        row["d"] = [_declaration(item) for item in found.declarations]
    if found.constants:
        row["c"] = found.constants
    if found.declarations_cut:
        row["dc"] = found.declarations_cut
    if found.constants_cut:
        row["cc"] = found.constants_cut
    if found.screens:
        row["s"] = list(found.screens)
    return json.dumps(row, ensure_ascii=False, separators=(",", ":"))


def decode(path: str, text: str) -> FileSurface | None:
    try:
        row = json.loads(text)
        if row.get("v") != FORMAT:
            return None
        constants = {str(name): (None if value is None else str(value)) for name, value in row.get("c", {}).items()}
        screens = tuple(str(name) for name in row.get("s", []))
        return FileSurface(path, [_read_declaration(item) for item in row.get("d", [])], constants, int(row.get("dc", 0)), int(row.get("cc", 0)), screens)
    except (ValueError, TypeError, KeyError, AttributeError, IndexError):
        return None


def write(conn: sqlite3.Connection, path: str, found: FileSurface | None) -> None:
    if found is not None and (found.declarations or found.constants or found.screens):
        conn.execute("INSERT OR REPLACE INTO index_meta(key, value) VALUES (?, ?)", (key(path), encode(found)))


def delete(conn: sqlite3.Connection, path: str) -> None:
    conn.execute("DELETE FROM index_meta WHERE key = ?", (key(path),))


def read_all(conn: sqlite3.Connection) -> list[FileSurface]:
    """As linhas de todos os arquivos, por caminho. Linha de formato que esta versão não lê fica de fora."""
    found: list[FileSurface] = []
    for stored, value in conn.execute("SELECT key, value FROM index_meta WHERE key >= ? AND key < ? ORDER BY key", (PREFIX, _AFTER_PREFIX)):
        decoded = decode(stored[len(PREFIX):], value)
        if decoded is not None:
            found.append(decoded)
    return found


def _declaration(item: Declaration) -> dict:
    row: dict = {"k": item.kind, "f": item.framework, "l": item.line}
    if item.method is not None:
        row["m"] = item.method
    if item.parents:
        row["p"] = [_written(parent) for parent in item.parents]
    if item.own is not None:
        row["o"] = _written(item.own)
    if item.blames_own:
        row["b"] = 1
    if item.component is not None:
        row["n"] = item.component
    if item.modules:
        row["i"] = list(item.modules)
    if item.lazy is not None:
        row["z"] = item.lazy
    if item.target is not None:
        row["t"] = _written(item.target)
    if item.partial:
        row["x"] = 1
    return row


def _read_declaration(row: dict) -> Declaration:
    return Declaration(
        kind=str(row["k"]),
        framework=str(row["f"]),
        line=int(row["l"]),
        method=None if row.get("m") is None else str(row["m"]),
        parents=tuple(_read_written(parent) for parent in row.get("p", [])),
        own=_read_written(row["o"]) if "o" in row else None,
        blames_own=bool(row.get("b")),
        component=None if row.get("n") is None else str(row["n"]),
        modules=tuple(str(specifier) for specifier in row.get("i", [])),
        lazy=None if row.get("z") is None else str(row["z"]),
        target=_read_written(row["t"]) if "t" in row else None,
        partial=bool(row.get("x")),
    )


def _written(found: Written) -> object:
    """Um literal só é o caso comum e vai como texto puro; o resto, como ``[texto, pedaços]`` (``1`` marca nome de constante)."""
    if found.parts == ((LITERAL, found.text),):
        return found.text
    parts = None if found.parts is None else [[1 if kind == CONSTANT else 0, text] for kind, text in found.parts]
    return [found.text, parts]


def _read_written(value: object) -> Written:
    if isinstance(value, str):
        return Written(value, ((LITERAL, value),))
    text, parts = value  # type: ignore[misc]
    if parts is None:
        return Written(str(text))
    return Written(str(text), tuple((CONSTANT if kind else LITERAL, str(piece)) for kind, piece in parts))
