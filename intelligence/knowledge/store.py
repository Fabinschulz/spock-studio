"""A camada de armazenamento do índice: onde o arquivo fica, o esquema, a sessão e a trava por arquivo. Não conhece documentos,
busca nem estrutura: quem lê ou grava o índice abre a sessão por aqui.
"""

from __future__ import annotations

import re
import sqlite3
import threading
from contextlib import contextmanager
from pathlib import Path

# 4: o arquivo entra inteiro. Um documento indexado com o teto antigo de trechos tem o mesmo hash e não seria refeito sem recriar as tabelas.
# 5: o mapa estrutural (provides, edges, scopes) sai do texto na indexação, e um documento já indexado não teria as suas linhas.
# 6: o esquema 6 do grafo (nodes, graph_edges, edge_evidence e a visão edges_compat) entra ao lado do mapa, e um índice já gravado não teria as linhas dele.
# 7: as arestas do esquema 6 passam a gravar extrator, confiança e evidência reais; as linhas da versão 6 tinham valores provisórios.
# 8: a linha do tempo do grafo (graph_revisions, edge_events e edge_events_monthly) e as revisões reais em nodes e graph_edges. O histórico não
#    atravessa uma mudança de esquema: o índice é refeito e a numeração recomeça na revisão 1.
# 9: o módulo de um arquivo vem do manifesto mais próximo (``knowledge.modules``), e ``documents`` ganha ``edges_dropped``, as arestas que o corte
#    de ``MAX_EDGES`` tirou. Um índice da versão 8 tem a regra de pasta e nenhum sinal de corte.
# 10: ``documents`` ganha ``extractor_fp``, o resumo dos extratores da linguagem do arquivo na hora em que ele foi extraído: quando a versão de uma
#     camada muda, só os arquivos daquela linguagem são extraídos de novo (``index.sync``), sem zerar a linha do tempo.
# 11: a tabela ``edges`` e a visão ``edges_compat`` saem (ninguém mais as lê: o mapa vem de ``graph_edges``), e ``chunks`` ganha ``chunk_no``, o
#     número que o FTS usa como ``rowid`` para um documento regravado sair do FTS por busca direta, e não por varredura da tabela inteira.
# 12: ``analysis_results`` guarda o resultado das análises pesadas (``reach``, ``attention``) por revisão do grafo (``knowledge.analysis.cache``). Um índice da versão 11 é
#     refeito e a linha do tempo recomeça na revisão 1.
SCHEMA_VERSION = 12
_PROJECT_ID = re.compile(r"^p-[0-9a-f]{12}$")
_locks: dict[str, threading.Lock] = {}
_locks_guard = threading.Lock()


class KnowledgeError(Exception):
    pass


def index_file(index_root: str, project_id: str) -> Path:
    if not isinstance(project_id, str) or not _PROJECT_ID.match(project_id):
        raise KnowledgeError("projeto inválido")
    if not isinstance(index_root, str) or not index_root:
        raise KnowledgeError("índice inválido")
    root = Path(index_root).resolve()
    target = (root / "projects" / project_id / "knowledge").resolve()
    if target.parent.parent != root / "projects":
        raise KnowledgeError("índice inválido")
    return target / "index.sqlite"


def prepare_for_write(index_root: str, path: Path) -> None:
    """Só quem grava cria a pasta do projeto e remove o índice antigo; consultar nunca mexe no disco."""
    try:
        path.parent.mkdir(parents=True, exist_ok=True)
        drop_legacy(Path(index_root).resolve(), path.parent.parent.name)
    except OSError as ex:
        raise KnowledgeError("índice indisponível") from ex


def drop_legacy(root: Path, project_id: str) -> None:
    """O índice da versão anterior ficava em <raiz>/<projectId>/index.sqlite; é reconstruível, então só é apagado."""
    legacy = root / project_id / "index.sqlite"
    if legacy.is_file():
        legacy.unlink(missing_ok=True)
        try:
            legacy.parent.rmdir()
        except OSError:
            pass


def guard(path: Path) -> threading.Lock:
    key = str(path)
    with _locks_guard:
        lock = _locks.get(key)
        if lock is None:
            lock = threading.Lock()
            _locks[key] = lock
        return lock


@contextmanager
def session(path: Path):
    """Falha de disco ou de SQLite (arquivo corrompido, banco travado) sai como `KnowledgeError`, que quem consulta sabe degradar."""
    try:
        with guard(path):
            conn = sqlite3.connect(path)
            try:
                ensure(conn)
                yield conn
                conn.commit()
            finally:
                conn.close()
    except (sqlite3.Error, OSError) as ex:
        raise KnowledgeError("índice indisponível") from ex


class SchemaMismatch(KnowledgeError):
    """O índice existe, mas foi gravado por outra versão do esquema: quem só lê não o interpreta nem o refaz."""

    def __init__(self, found: int) -> None:
        super().__init__("índice de outra versão do esquema")
        self.found = found


@contextmanager
def read_session(path: Path):
    """
    A sessão de quem lê um índice que não é seu (a comparação de dois projetos): o SQLite abre o arquivo somente para leitura, então nada aqui
    cria o arquivo, aplica o esquema ou grava. ``session`` não serve a esse leitor, porque ``ensure`` refaz o índice de outra versão do esquema;
    aqui a versão diferente sai como ``SchemaMismatch`` e o arquivo fica como estava. Não segura a trava do arquivo: quem grava não espera por quem só lê.
    """
    try:
        conn = sqlite3.connect(f"{path.resolve().as_uri()}?mode=ro", uri=True)
        try:
            found = conn.execute("PRAGMA user_version").fetchone()[0]
            if found != SCHEMA_VERSION:
                raise SchemaMismatch(found)
            yield conn
        finally:
            conn.close()
    except (sqlite3.Error, OSError) as ex:
        raise KnowledgeError("índice indisponível") from ex


SCHEMA = """
        CREATE TABLE IF NOT EXISTS documents (
            path TEXT PRIMARY KEY,
            content_hash TEXT NOT NULL,
            version INTEGER NOT NULL,
            language TEXT NOT NULL,
            module TEXT NOT NULL,
            indexed_at TEXT NOT NULL,
            technologies TEXT NOT NULL DEFAULT '',
            edges_dropped INTEGER NOT NULL DEFAULT 0,
            extractor_fp TEXT NOT NULL DEFAULT ''
        );
        CREATE TABLE IF NOT EXISTS chunks (
            chunk_no INTEGER PRIMARY KEY,
            chunk_id TEXT NOT NULL UNIQUE,
            path TEXT NOT NULL,
            content_hash TEXT NOT NULL,
            kind TEXT NOT NULL,
            heading TEXT NOT NULL,
            start_line INTEGER NOT NULL,
            body TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS chunks_path ON chunks(path);
        CREATE VIRTUAL TABLE IF NOT EXISTS chunks_fts USING fts5(
            body,
            terms,
            chunk_id UNINDEXED,
            project_id UNINDEXED,
            tokenize = 'unicode61 remove_diacritics 2'
        );
        CREATE TABLE IF NOT EXISTS symbols (
            name TEXT NOT NULL,
            tail TEXT NOT NULL,
            chunk_id TEXT NOT NULL,
            path TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS symbols_name ON symbols(name);
        CREATE INDEX IF NOT EXISTS symbols_tail ON symbols(tail);
        CREATE INDEX IF NOT EXISTS symbols_path ON symbols(path);
        CREATE TABLE IF NOT EXISTS provides (
            key TEXT NOT NULL,
            scope TEXT NOT NULL,
            path TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS provides_key ON provides(key);
        CREATE INDEX IF NOT EXISTS provides_path ON provides(path);
        CREATE TABLE IF NOT EXISTS scopes (
            path TEXT NOT NULL,
            namespace TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS scopes_path ON scopes(path);
        CREATE TABLE IF NOT EXISTS nodes (
            id TEXT PRIMARY KEY,
            kind TEXT NOT NULL,
            qualified_name TEXT NOT NULL,
            file TEXT,
            start_line INTEGER,
            end_line INTEGER,
            module_id TEXT,
            language TEXT,
            first_revision INTEGER NOT NULL,
            last_revision INTEGER NOT NULL,
            status TEXT NOT NULL DEFAULT 'live'
        ) WITHOUT ROWID;
        CREATE INDEX IF NOT EXISTS nodes_file ON nodes(file);
        CREATE TABLE IF NOT EXISTS graph_edges (
            id TEXT NOT NULL,
            kind TEXT NOT NULL,
            source_id TEXT NOT NULL,
            target_id TEXT,
            target_key TEXT NOT NULL,
            confidence TEXT NOT NULL,
            extractor TEXT NOT NULL,
            weight INTEGER NOT NULL DEFAULT 1,
            first_revision INTEGER NOT NULL,
            last_revision INTEGER NOT NULL,
            owner_file TEXT NOT NULL,
            PRIMARY KEY (owner_file, id)
        ) WITHOUT ROWID;
        CREATE INDEX IF NOT EXISTS ge_target ON graph_edges(target_id, kind) WHERE target_id IS NOT NULL;
        CREATE INDEX IF NOT EXISTS ge_key ON graph_edges(target_key, kind);
        CREATE INDEX IF NOT EXISTS ge_repeated ON graph_edges(weight) WHERE weight > 1;
        CREATE TABLE IF NOT EXISTS edge_evidence (
            edge_id TEXT NOT NULL,
            file TEXT NOT NULL,
            start_line INTEGER,
            end_line INTEGER,
            snippet_hash TEXT
        );
        CREATE INDEX IF NOT EXISTS ee_edge ON edge_evidence(edge_id);
        CREATE TABLE IF NOT EXISTS graph_revisions (
            revision INTEGER PRIMARY KEY,
            head TEXT NOT NULL,
            extractors_hash TEXT NOT NULL,
            created_at TEXT NOT NULL,
            nodes INTEGER NOT NULL,
            edges INTEGER NOT NULL
        );
        CREATE TABLE IF NOT EXISTS edge_events (
            revision INTEGER NOT NULL,
            edge_id TEXT NOT NULL,
            event TEXT NOT NULL,
            kind TEXT NOT NULL,
            source_id TEXT NOT NULL,
            target_key TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS edge_events_revision ON edge_events(revision);
        CREATE TABLE IF NOT EXISTS edge_events_monthly (
            month TEXT NOT NULL,
            kind TEXT NOT NULL,
            added INTEGER NOT NULL,
            removed INTEGER NOT NULL,
            PRIMARY KEY (month, kind)
        ) WITHOUT ROWID;
        CREATE TABLE IF NOT EXISTS analysis_results (
            revision INTEGER NOT NULL,
            kind TEXT NOT NULL,
            scope_key TEXT NOT NULL,
            payload TEXT NOT NULL,
            size INTEGER NOT NULL,
            created_at TEXT NOT NULL,
            PRIMARY KEY (revision, kind, scope_key)
        );
        CREATE TABLE IF NOT EXISTS index_meta (
            key TEXT PRIMARY KEY,
            value TEXT NOT NULL
        );
        """


def ensure(conn: sqlite3.Connection) -> None:
    version = conn.execute("PRAGMA user_version").fetchone()[0]
    if version == SCHEMA_VERSION:
        conn.executescript(SCHEMA)
        return
    # Num índice novo cada instrução do esquema, fora de uma transação, grava e sincroniza o disco por conta própria: medido, 250 ms contra
    # 20 ms numa máquina local, e segundos num runner de disco lento, tempo que a execução do fluxo gasta do seu limite. Numa transação só, o disco é
    # sincronizado uma vez.
    # ``edges`` e ``edges_compat`` não são mais criadas, mas um índice das versões 5 a 10 ainda as tem: saem junto, para o arquivo não carregá-las.
    drops = "DROP VIEW IF EXISTS edges_compat;" + "".join(
        f"DROP TABLE IF EXISTS {table};"
        for table in (
            "documents", "chunks", "chunks_fts", "symbols", "provides", "edges", "scopes", "index_meta",
            "nodes", "graph_edges", "edge_evidence", "graph_revisions", "edge_events", "edge_events_monthly", "analysis_results",
        )
    )
    conn.executescript(f"BEGIN IMMEDIATE;{drops}PRAGMA user_version = {SCHEMA_VERSION};{SCHEMA}COMMIT;")


def begin(conn: sqlite3.Connection) -> None:
    # Fora de uma transação, cada SAVEPOINT abria a sua e o RELEASE gravava em disco: uma gravação por documento, e a rodada de 1,5
    # milhão de caracteres levava segundos. Com a transação aberta, a sincronização grava uma vez, no fim. Ela só começa quando há o
    # que gravar: a lista em que nada mudou continua sem pedir a trava de escrita.
    if not conn.in_transaction:
        conn.execute("BEGIN IMMEDIATE")
