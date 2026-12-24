"""Onde fica no índice o que o leitor de bordas tirou de cada arquivo: uma linha de ``index_meta`` por arquivo, na chave ``external:<caminho>``.

O nó ``external_api`` e a aresta ``calls_external`` (``knowledge.graph_rows``) dizem **que** o arquivo chama para fora e em que linha. O que não cabe nas
colunas de ``nodes`` fica aqui: o verbo, o método chamado, quem recebe a chamada e a URL como foi escrita (os pedaços literais, os nomes de constante e
os parâmetros), mais as constantes de texto de C#. A URL só se resolve na consulta (``knowledge.analysis.external_calls``), porque a constante pode
estar em outro arquivo: é a mesma divisão de ``knowledge.surface_rows``.

Ficar em ``index_meta`` evita subir ``SCHEMA_VERSION``, pelo mesmo motivo de lá: um índice do esquema 12 já tem a tabela, e subir o esquema refaria
todos os índices e recomeçaria a linha do tempo de todo projeto. O formato é versionado (``v``): uma linha de formato desconhecido é lida como
arquivo sem chamada, nunca como erro. O trecho do código não é gravado: a evidência é a linha e o hash que a aresta já guarda.
"""

from __future__ import annotations

import json
import sqlite3

from knowledge.external import CONSTANT, LITERAL, PARAM, Call, FileCalls, Written

PREFIX = "external:"
# ``;`` é o caractere seguinte a ``:``: a faixa de chaves que começam com o prefixo, por índice, sem ``LIKE``.
_AFTER_PREFIX = "external;"
FORMAT = 1
_CODES = {LITERAL: 0, CONSTANT: 1, PARAM: 2}
_KINDS = {code: kind for kind, code in _CODES.items()}


def key(path: str) -> str:
    return PREFIX + path


def encode(found: FileCalls) -> str:
    row: dict = {"v": FORMAT}
    if found.calls:
        row["c"] = [_call(call) for call in found.calls]
    if found.constants:
        row["k"] = found.constants
    if found.calls_cut:
        row["cc"] = found.calls_cut
    return json.dumps(row, ensure_ascii=False, separators=(",", ":"))


def decode(path: str, text: str) -> FileCalls | None:
    try:
        row = json.loads(text)
        if row.get("v") != FORMAT:
            return None
        constants = {str(name): (None if value is None else str(value)) for name, value in row.get("k", {}).items()}
        return FileCalls(path, [_read_call(item) for item in row.get("c", [])], constants, int(row.get("cc", 0)))
    except (ValueError, TypeError, KeyError, AttributeError, IndexError):
        return None


def write(conn: sqlite3.Connection, path: str, found: FileCalls | None) -> None:
    # As constantes só servem a chamadas: um arquivo sem chamada não grava linha.
    if found is not None and found.calls:
        conn.execute("INSERT OR REPLACE INTO index_meta(key, value) VALUES (?, ?)", (key(path), encode(found)))


def delete(conn: sqlite3.Connection, path: str) -> None:
    conn.execute("DELETE FROM index_meta WHERE key = ?", (key(path),))


def read_all(conn: sqlite3.Connection) -> list[FileCalls]:
    """As linhas de todos os arquivos, por caminho. Linha de formato que esta versão não lê fica de fora."""
    found: list[FileCalls] = []
    for stored, value in conn.execute("SELECT key, value FROM index_meta WHERE key >= ? AND key < ? ORDER BY key", (PREFIX, _AFTER_PREFIX)):
        decoded = decode(stored[len(PREFIX):], value)
        if decoded is not None:
            found.append(decoded)
    return found


def _call(item: Call) -> dict:
    row: dict = {"l": item.line, "w": item.called, "u": _written(item.url)}
    if item.end_line and item.end_line != item.line:
        row["e"] = item.end_line
    if item.method is not None:
        row["m"] = item.method
    if item.receiver:
        row["r"] = item.receiver
    if item.sites != 1:
        row["n"] = item.sites
    return row


def _read_call(row: dict) -> Call:
    line = int(row["l"])
    return Call(
        line=line,
        called=str(row["w"]),
        url=_read_written(row["u"]),
        method=None if row.get("m") is None else str(row["m"]),
        receiver=str(row.get("r", "")),
        end_line=int(row.get("e", line)),
        sites=int(row.get("n", 1)),
    )


def _written(found: Written) -> object:
    """Um literal só é o caso comum e vai como texto puro; o resto, como ``[texto, pedaços]`` (``1`` marca constante e ``2`` parâmetro)."""
    if found.parts == ((LITERAL, found.text),):
        return found.text
    parts = None if found.parts is None else [[_CODES[kind], text] for kind, text in found.parts]
    return [found.text, parts]


def _read_written(value: object) -> Written:
    if isinstance(value, str):
        return Written(value, ((LITERAL, value),))
    text, parts = value  # type: ignore[misc]
    if parts is None:
        return Written(str(text))
    return Written(str(text), tuple((_KINDS[int(kind)], str(piece)) for kind, piece in parts))
