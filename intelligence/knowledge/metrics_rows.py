"""Onde as medidas de tamanho e complexidade de cada arquivo ficam no índice: uma linha de ``index_meta`` por arquivo, na chave ``metrics:<caminho>``.

A medida é derivada do texto do arquivo, então nasce e morre com ele (``index._replace`` grava e ``index._delete`` apaga) e a reextração por linguagem
(``extract.REVISION``) a refaz sem tocar na linha do tempo. Ficar em ``index_meta`` evita subir ``SCHEMA_VERSION``: um índice do esquema 12 já tem a tabela, e
subir o esquema refaria todos os índices e recomeçaria a linha do tempo de todo projeto. Uma coluna em ``documents`` é a casa natural quando o esquema subir de
qualquer modo. O formato é versionado (``v``): uma linha de formato desconhecido é lida como arquivo sem medida, nunca como erro.
"""

from __future__ import annotations

import json
import sqlite3

from knowledge.code_metrics import FileMetrics, Standout

PREFIX = "metrics:"
# ``;`` é o caractere seguinte a ``:``: a faixa de chaves que começam com o prefixo, por índice, sem ``LIKE`` (que não usa o índice com a configuração padrão).
_AFTER_PREFIX = "metrics;"
FORMAT = 1


def key(path: str) -> str:
    return PREFIX + path


def encode(found: FileMetrics) -> str:
    """O JSON mais curto que carrega a medida: o índice guarda uma linha por arquivo de código."""
    row: dict = {"v": FORMAT, "l": found.lines, "c": found.code_lines, "m": found.methods}
    for name, standout in (("lo", found.longest), ("br", found.branchiest), ("de", found.deepest)):
        if standout is not None:
            row[name] = [standout.name, standout.line, standout.value]
    if found.generated:
        row["g"] = 1
    return json.dumps(row, ensure_ascii=False, separators=(",", ":"))


def decode(text: str) -> FileMetrics | None:
    try:
        row = json.loads(text)
        if row.get("v") != FORMAT:
            return None
        return FileMetrics(
            int(row["l"]), int(row["c"]), None if row["m"] is None else int(row["m"]),
            _standout(row.get("lo")), _standout(row.get("br")), _standout(row.get("de")), bool(row.get("g")),
        )
    except (ValueError, TypeError, KeyError, AttributeError):
        return None


def _standout(value: object) -> Standout | None:
    if value is None:
        return None
    name, line, number = value  # type: ignore[misc]
    return Standout(str(name), int(line), int(number))


def write(conn: sqlite3.Connection, path: str, found: FileMetrics | None) -> None:
    if found is not None:
        conn.execute("INSERT OR REPLACE INTO index_meta(key, value) VALUES (?, ?)", (key(path), encode(found)))


def delete(conn: sqlite3.Connection, path: str) -> None:
    conn.execute("DELETE FROM index_meta WHERE key = ?", (key(path),))


def read_all(conn: sqlite3.Connection) -> dict[str, FileMetrics]:
    """Todas as medidas do índice, por caminho. Linha de formato que esta versão não lê fica de fora."""
    found: dict[str, FileMetrics] = {}
    for stored, value in conn.execute("SELECT key, value FROM index_meta WHERE key >= ? AND key < ?", (PREFIX, _AFTER_PREFIX)):
        decoded = decode(value)
        if decoded is not None:
            found[stored[len(PREFIX):]] = decoded
    return found
