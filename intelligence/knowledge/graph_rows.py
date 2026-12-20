"""As linhas do esquema 6 (``nodes``, ``graph_edges``, ``edge_evidence``) que cada arquivo possui, gravadas ao lado de ``edges``.

Todas as linhas pertencem ao arquivo que as gerou (``owner_file`` nas arestas, ``file`` nos nós), então reindexar ou remover um
arquivo apaga e regrava só as dele. Por isso a aresta guarda a chave bruta que o arquivo procura (``cs:Pedido``) e não o nó de
destino: a ligação depende dos outros arquivos e continua sendo feita na consulta (``knowledge.graph``). O desenho e as
alternativas estão em ``docs/project-brain/intelligence-2/04_KNOWLEDGE_GRAPH_SPEC.md`` (seção 5).

Nenhum leitor lê estas tabelas ainda: a visão ``edges_compat`` prova que elas reproduzem ``edges``, e a entrega 3.9 troca a leitura.
"""

from __future__ import annotations

import hashlib
import sqlite3

from knowledge.structure import Relations

FILE = "file"
SYMBOL = "symbol"
# Os prefixos de ``provides`` cuja chave nomeia um tipo declarado: viram nó ``symbol``. Os demais (``path:``, ``py:``, ``name:``) são
# apelidos do arquivo e ficam só em ``provides``. Um prefixo novo funciona sem entrar aqui; entrar só o faz aparecer como nó.
SYMBOL_PREFIXES = frozenset({"cs", "jvm"})

# PROVISÓRIO até a entrega 3.6 (confiança e evidência por aresta) e a 3.7 (revisões): valores fixos que não afirmam nada sobre a aresta.
PROVISIONAL_CONFIDENCE = "extracted"
PROVISIONAL_EXTRACTOR = "provisional@0"
NO_REVISION = 0
LIVE = "live"


def file_id(path: str) -> str:
    return f"{FILE}:{path}"


def edge_id(kind: str, source_id: str, target_key: str, extractor: str = PROVISIONAL_EXTRACTOR) -> str:
    """Estável entre reindexações do mesmo arquivo: é o que a linha do tempo da 3.7 vai usar para dizer que a aresta é a mesma."""
    text = "\0".join((kind, source_id, target_key, extractor))
    return hashlib.blake2b(text.encode("utf-8"), digest_size=8).hexdigest()


def write(
    conn: sqlite3.Connection,
    path: str,
    language: str,
    module: str,
    relations: Relations,
    path_edges: list[tuple[str, str]],
) -> None:
    """
    ``relations.edges`` são arestas por chave (``target_id`` nulo, ligadas na consulta); ``path_edges`` são as que já apontam para um
    caminho (commit para arquivo, links do motor), e o destino delas é o nó de arquivo, de id determinístico e sem consulta.
    Chame depois de ``delete``: as linhas antigas do arquivo já saíram.
    """
    source_id = file_id(path)
    nodes: dict[str, tuple] = {
        source_id: (source_id, FILE, path, path, None, None, module, language, NO_REVISION, NO_REVISION, LIVE)
    }
    for key, scope in relations.provides:
        prefix, _, name = key.partition(":")
        if prefix not in SYMBOL_PREFIXES:
            continue
        node = f"{SYMBOL}:{path}#{key}@{scope}"
        qualified = f"{scope}.{name}" if scope else name
        nodes.setdefault(node, (node, SYMBOL, qualified, path, None, None, module, language, NO_REVISION, NO_REVISION, LIVE))
    conn.executemany("INSERT INTO nodes VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)", nodes.values())

    # A mesma chave pode repetir no arquivo (listas de commits e de links não são deduplicadas na origem): ``weight`` conta.
    weights: dict[tuple[str, str, str | None], int] = {}
    for kind, target in relations.edges:
        weights[(kind, target, None)] = weights.get((kind, target, None), 0) + 1
    for kind, target in path_edges:
        key = (kind, target, file_id(target))
        weights[key] = weights.get(key, 0) + 1
    conn.executemany(
        "INSERT INTO graph_edges(id, kind, source_id, target_id, target_key, confidence, extractor, weight, first_revision, last_revision, owner_file) "
        "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
        [
            (edge_id(kind, source_id, target), kind, source_id, target_id, target, PROVISIONAL_CONFIDENCE, PROVISIONAL_EXTRACTOR,
             weight, NO_REVISION, NO_REVISION, path)
            for (kind, target, target_id), weight in weights.items()
        ],
    )


def delete(conn: sqlite3.Connection, path: str) -> None:
    conn.execute("DELETE FROM edge_evidence WHERE edge_id IN (SELECT id FROM graph_edges WHERE owner_file = ?)", (path,))
    conn.execute("DELETE FROM graph_edges WHERE owner_file = ?", (path,))
    conn.execute("DELETE FROM nodes WHERE file = ?", (path,))
