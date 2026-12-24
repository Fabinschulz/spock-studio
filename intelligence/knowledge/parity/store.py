"""O armazenamento próprio de um par: onde o arquivo fica, o esquema, e ler, gravar e apagar o que o espaço registra.

O arquivo é ``<raiz>/parity/<pairId>/space.sqlite``, fora de ``<raiz>/projects``, onde ficam os índices: apagar a pasta do par não toca em índice
nenhum. Guarda o projeto e a revisão do grafo de cada lado no momento em que o espaço foi aberto; é contra isso que ``report`` diz se a comparação
ainda vale. Não conhece índice, fatia nem resposta. As tabelas do casamento nascem vazias aqui e quem as lê e grava é ``match_store``.

Gravar é sempre refazer: o arquivo novo nasce ao lado e entra no lugar do antigo de uma vez, de modo que quem lê nunca encontra um espaço pela
metade e um espaço desatualizado não deixa resto: o casamento guardado sai junto. Um arquivo de outra versão do esquema, ou que o SQLite não
abre, sai como ``ParityError``, e abrir o espaço de novo o refaz.
"""

from __future__ import annotations

import os
import re
import sqlite3
from dataclasses import dataclass
from pathlib import Path

from contracts.parity import LEGACY, MODERN
from knowledge import store as index_store

SCHEMA_VERSION = 2
_PAIR_ID = re.compile(r"^pair-[0-9a-f]{12}$")
_FOLDER = "parity"
_FILE = "space.sqlite"
_CREATED_AT = "created_at"

_SCHEMA = f"""
    CREATE TABLE space_sides (
        role TEXT PRIMARY KEY,
        project_id TEXT NOT NULL,
        graph_revision INTEGER NOT NULL
    ) WITHOUT ROWID;
    CREATE TABLE space_meta (
        key TEXT PRIMARY KEY,
        value TEXT NOT NULL
    ) WITHOUT ROWID;
    CREATE TABLE match_meta (
        key TEXT PRIMARY KEY,
        value TEXT NOT NULL
    ) WITHOUT ROWID;
    CREATE TABLE correspondences (
        position INTEGER PRIMARY KEY,
        id TEXT NOT NULL UNIQUE,
        kind TEXT NOT NULL,
        legacy_capability TEXT NOT NULL,
        modern_capability TEXT NOT NULL,
        body TEXT NOT NULL
    );
    CREATE TABLE unmatched (
        role TEXT NOT NULL,
        position INTEGER NOT NULL,
        capability TEXT NOT NULL,
        body TEXT NOT NULL,
        PRIMARY KEY (role, position)
    ) WITHOUT ROWID;
    PRAGMA user_version = {SCHEMA_VERSION};
"""


class ParityError(Exception):
    pass


@dataclass(frozen=True)
class RecordedSide:
    project_id: str
    graph_revision: int


@dataclass(frozen=True)
class Recorded:
    """O que o espaço guardou quando foi aberto: o projeto e a revisão do grafo de cada lado."""

    legacy: RecordedSide
    modern: RecordedSide
    created_at: str

    def side(self, role: str) -> RecordedSide:
        return self.legacy if role == LEGACY else self.modern


def space_file(root: str, pair_id: str) -> Path:
    if not isinstance(pair_id, str) or not _PAIR_ID.match(pair_id):
        raise ParityError("par inválido")
    if not isinstance(root, str) or not root:
        raise ParityError("raiz inválida")
    base = Path(root).resolve()
    target = (base / _FOLDER / pair_id).resolve()
    if target.parent != base / _FOLDER:
        raise ParityError("raiz inválida")
    return target / _FILE


def read(root: str, pair_id: str) -> Recorded | None:
    """O que o espaço do par registra, ou ``None`` quando ele não existe. Ler nunca cria nem altera o arquivo."""
    file = space_file(root, pair_id)
    with index_store.guard(file):
        if not file.exists():
            return None
        try:
            conn = sqlite3.connect(f"{file.as_uri()}?mode=ro", uri=True)
            try:
                if conn.execute("PRAGMA user_version").fetchone()[0] != SCHEMA_VERSION:
                    raise ParityError("espaço de outra versão")
                sides = {role: RecordedSide(project, revision) for role, project, revision in conn.execute("SELECT role, project_id, graph_revision FROM space_sides")}
                created = conn.execute("SELECT value FROM space_meta WHERE key = ?", (_CREATED_AT,)).fetchone()
            finally:
                conn.close()
        except (sqlite3.Error, OSError) as ex:
            raise ParityError("espaço indisponível") from ex
    if set(sides) != {LEGACY, MODERN} or created is None:
        raise ParityError("espaço incompleto")
    return Recorded(sides[LEGACY], sides[MODERN], created[0])


def create(root: str, pair_id: str, legacy: RecordedSide, modern: RecordedSide, created_at: str) -> Recorded:
    """Grava o espaço do par do zero, no lugar do que houver."""
    file = space_file(root, pair_id)
    fresh = file.with_name(_FILE + ".new")
    with index_store.guard(file):
        try:
            file.parent.mkdir(parents=True, exist_ok=True)
            fresh.unlink(missing_ok=True)
            conn = sqlite3.connect(fresh)
            try:
                conn.executescript(_SCHEMA)
                conn.executemany(
                    "INSERT INTO space_sides(role, project_id, graph_revision) VALUES (?, ?, ?)",
                    [(LEGACY, legacy.project_id, legacy.graph_revision), (MODERN, modern.project_id, modern.graph_revision)],
                )
                conn.execute("INSERT INTO space_meta(key, value) VALUES (?, ?)", (_CREATED_AT, created_at))
                conn.commit()
            finally:
                conn.close()
            os.replace(fresh, file)
        except (sqlite3.Error, OSError) as ex:
            raise ParityError("espaço indisponível") from ex
    return Recorded(legacy, modern, created_at)


def drop(root: str, pair_id: str) -> bool:
    """Apaga o espaço do par e diz se havia um. Só mexe na pasta do par."""
    file = space_file(root, pair_id)
    with index_store.guard(file):
        try:
            existed = file.exists()
            for item in (file, file.with_name(_FILE + ".new")):
                item.unlink(missing_ok=True)
            if file.parent.is_dir() and not any(file.parent.iterdir()):
                file.parent.rmdir()
            return existed
        except OSError as ex:
            raise ParityError("espaço indisponível") from ex
