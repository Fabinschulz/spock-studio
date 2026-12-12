"""O índice fica fora do projeto e não chama modelo nem embeddings. É reconstruível: se o esquema mudar, ele é apagado e o
motor reenvia os textos.
"""

from __future__ import annotations

import json
import re
import sqlite3
import sys
import threading
import traceback
from contextlib import contextmanager
from datetime import datetime, timezone
from pathlib import Path

from knowledge import code_language as language_estimate
from knowledge.chunking import MAX_CHUNKS, chunk, language_of
from knowledge.structure import extract

# 4: o arquivo entra inteiro. Um documento indexado com o teto antigo de trechos tem o mesmo hash e não seria refeito sem recriar as tabelas.
# 5: o mapa estrutural (provides, edges, scopes) sai do texto na indexação, e um documento já indexado não teria as suas linhas.
SCHEMA_VERSION = 5
# O mesmo teto do motor (KnowledgeSources.MaxChars), para quem chama sem passar por ele.
MAX_TEXT_CHARS = 400_000
_PROJECT_ID = re.compile(r"^p-[0-9a-f]{12}$")
_HASH = re.compile(r"^[0-9a-f]{64}$")
_TOKEN = re.compile(r"[^\W_]{2,}", re.UNICODE)
_CAMEL = re.compile(r"(?<=[a-z0-9])(?=[A-Z])|[_\-.]+")
_FRONTMATTER = re.compile(r"\A---\n(?P<body>.*?)\n---\n", re.DOTALL)
_TECHNOLOGIES = re.compile(r"^technologies:[ \t]*(?P<value>.*)$", re.MULTILINE)
_TECHNOLOGY_ID = re.compile(r"^[a-z0-9-]{1,40}$")
_BLOCKED_DIRS = {
    "node_modules", "bin", "obj", ".git", "dist", "build", ".next", "target", ".venv", "venv", "__pycache__",
}
# Os commits do histórico do git: documentos próprios, com a sincronização própria (escopo "activity" em ``sync``).
ACTIVITY_PREFIX = "@activity/"
TOUCHES = "touches"
# Pesos das colunas do FTS no BM25, na ordem em que a tabela as declara: o corpo do trecho e os termos (título e símbolos).
BM25_WEIGHTS = {"body": 1.0, "terms": 3.0}
_BM25 = f"bm25(chunks_fts, {BM25_WEIGHTS['body']}, {BM25_WEIGHTS['terms']})"
# Do melhor para o pior: o nome inteiro, o membro final de um nome qualificado, um nome que contém o radical do glossário.
SYMBOL_TIERS = ("exact", "tail", "stem")
_SYMBOL_SCORES = (1.0, 0.5, 0.35)
# Os outros tipos de aresta que um documento do motor aponta (a análise de arquitetura, um pull request, uma execução, uma versão).
LINK_KINDS = ("violates", "changes", "anchors", "includes")
_ACTIVITY_DAY = re.compile(r"^Data: (\d{4}-\d{2}-\d{2}(?:T\d{2}:\d{2}:\d{2}Z)?)$", re.MULTILINE)
_locks: dict[str, threading.Lock] = {}
_locks_guard = threading.Lock()


class KnowledgeError(Exception):
    pass


def manifest(index_root: str, project_id: str) -> list[dict]:
    path = _index_file(index_root, project_id)
    if not path.exists():
        return []
    with _session(path) as conn:
        rows = conn.execute("SELECT path, content_hash FROM documents").fetchall()
    return [{"path": row[0], "hash": row[1]} for row in rows]


def indexed_at(index_root: str, project_id: str, paths: list[str]) -> dict[str, str]:
    """Quando cada documento foi indexado pela última vez (ISO 8601, UTC). Caminho que não está no índice não aparece."""
    wanted = list(dict.fromkeys(paths))
    path = _index_file(index_root, project_id)
    if not wanted or not path.exists():
        return {}
    found: dict[str, str] = {}
    with _session(path) as conn:
        for start in range(0, len(wanted), 500):
            batch = wanted[start : start + 500]
            marks = ",".join("?" * len(batch))
            for document, at in conn.execute(f"SELECT path, indexed_at FROM documents WHERE path IN ({marks})", batch):
                found[document] = at
    return found


def sync(index_root: str, project_id: str, sources: list, scope: str = "files", remove: tuple[str, ...] = (), keep: int = 0) -> dict:
    """
    No escopo ``files`` a lista é a verdade inteira dos documentos que não são commits: o que não vier nela sai. No escopo
    ``activity`` só os commits entram e só saem os pedidos em ``remove``; ``keep``
    apara os mais antigos. Cada escopo nunca toca nos documentos do outro: o histórico do git não é lido por quem monta a lista de
    arquivos, e ela não pode apagá-lo.
    """
    path = _index_file(index_root, project_id)
    _prepare_for_write(index_root, path)
    activity = scope == "activity"
    incoming = [_source(item) for item in sources]
    incoming = [item for item in incoming if item is not None and item["path"].startswith(ACTIVITY_PREFIX) == activity]
    with _session(path) as conn:
        known = {
            row[0]: (row[1], row[2])
            for row in conn.execute("SELECT path, content_hash, version FROM documents")
            if row[0].startswith(ACTIVITY_PREFIX) == activity
        }
        seen: set[str] = set()
        updated = unchanged = pending = 0
        problems: list[str] = []
        for item in incoming:
            seen.add(item["path"])
            previous = known.get(item["path"])
            if previous and previous[0] == item["hash"]:
                unchanged += 1
                continue
            if "text" not in item:
                pending += 1
                continue
            _begin(conn)
            # Um documento que o banco recusa fica de fora sozinho: desfazer o lote inteiro deixaria o projeto sem índice.
            conn.execute("SAVEPOINT documento")
            try:
                written = _replace(conn, project_id, item, (previous[1] + 1) if previous else 1)
            except sqlite3.IntegrityError as ex:
                conn.execute("ROLLBACK TO documento")
                conn.execute("RELEASE documento")
                _log_skipped(ex)
                problems.append(item["path"])
                continue
            conn.execute("RELEASE documento")
            if written == 0:
                problems.append(item["path"])
            updated += 1
        removed = 0
        # No escopo activity só sai o que foi pedido: uma lista de commits é um acréscimo, não a lista inteira.
        explicit = set(remove)
        for old in list(known):
            if old in seen or (activity and old not in explicit):
                continue
            _begin(conn)
            _delete(conn, old)
            removed += 1
        if activity and keep > 0:
            removed += _trim_activity(conn, keep)
        # A estimativa do idioma só se refaz quando o conjunto de arquivos mudou (ou ainda não foi feita): a lista em que nada mudou
        # continua sem pedir a trava de escrita.
        if not activity and (updated or removed or _stored_code_language(conn) is None):
            _begin(conn)
            _store_code_language(conn)
        documents = conn.execute("SELECT COUNT(*) FROM documents").fetchone()[0]
        chunks = conn.execute("SELECT COUNT(*) FROM chunks").fetchone()[0]
        orphans = conn.execute("SELECT COUNT(*) FROM documents d WHERE NOT EXISTS (SELECT 1 FROM chunks c WHERE c.path = d.path)").fetchone()[0]
        # O chunking para no teto de trechos por arquivo: quem chegou nele perdeu o fim, e isso precisa aparecer.
        truncated = conn.execute(
            "SELECT COUNT(*) FROM (SELECT path FROM chunks GROUP BY path HAVING COUNT(*) >= ?)", (MAX_CHUNKS,)
        ).fetchone()[0]
    return {
        "updated": updated, "unchanged": unchanged, "removed": removed, "pending": pending,
        "documents": documents, "chunks": chunks, "truncated": truncated, "valid": not problems and orphans == 0,
    }


_CODE_LANGUAGE = "code_language"


def code_language(index_root: str, project_id: str) -> dict | None:
    """
    O idioma do código do projeto (ver ``knowledge.code_language``), como a última sincronização o guardou. Um índice anterior a esta
    estimativa a calcula na hora, sem gravar: consultar nunca mexe no disco. Sem índice, ``None``.
    """
    path = _index_file(index_root, project_id)
    if not path.exists():
        return None
    with _session(path) as conn:
        stored = _stored_code_language(conn)
        return stored if stored is not None else _estimate_code_language(conn)


def _stored_code_language(conn: sqlite3.Connection) -> dict | None:
    row = conn.execute("SELECT value FROM index_meta WHERE key = ?", (_CODE_LANGUAGE,)).fetchone()
    if row is None:
        return None
    try:
        value = json.loads(row[0])
    except ValueError:
        return None
    return value if isinstance(value, dict) and value.get("v") == language_estimate.VERSION else None


def _estimate_code_language(conn: sqlite3.Connection) -> dict:
    names = conn.execute("SELECT DISTINCT name, path FROM symbols LIMIT ?", (language_estimate.MAX_NAMES,)).fetchall()
    paths = [row[0] for row in conn.execute("SELECT path FROM documents LIMIT ?", (language_estimate.MAX_PATHS,))]
    headings = [
        row[0]
        for row in conn.execute(
            "SELECT DISTINCT heading FROM chunks WHERE path LIKE '%.md' AND substr(path, 1, 1) <> '@' AND heading <> '' LIMIT ?",
            (language_estimate.MAX_HEADINGS,),
        )
    ]
    return language_estimate.estimate_rows(names, paths, headings)


def _store_code_language(conn: sqlite3.Connection) -> None:
    conn.execute(
        "INSERT OR REPLACE INTO index_meta(key, value) VALUES (?, ?)", (_CODE_LANGUAGE, json.dumps(_estimate_code_language(conn)))
    )


def _trim_activity(conn: sqlite3.Connection, keep: int) -> int:
    """Fica com os ``keep`` commits mais recentes (pela data do documento; empate pelo caminho) e apaga o resto."""
    dated = []
    for path, body in conn.execute(
        "SELECT d.path, c.body FROM documents d JOIN chunks c ON c.path = d.path WHERE substr(d.path, 1, ?) = ? ORDER BY c.start_line",
        (len(ACTIVITY_PREFIX), ACTIVITY_PREFIX),
    ):
        found = _ACTIVITY_DAY.search(body)
        dated.append((found.group(1) if found else "", path))
    paths = {}
    for day, path in dated:
        paths.setdefault(path, day)
    if len(paths) <= keep:
        return 0
    ordered = sorted(paths.items(), key=lambda item: (item[1], item[0]), reverse=True)
    stale = [path for path, _ in ordered[keep:]]
    _begin(conn)
    for path in stale:
        _delete(conn, path)
    return len(stale)


def lexical(index_root: str, project_id: str, query: str, limit: int = 20, prefixes: tuple[str, ...] | None = None) -> list[dict]:
    """``prefixes`` restringe a busca aos documentos cujo caminho começa por um deles (ver ``_scope``)."""
    return [hit for hit, _ in lexical_scored(index_root, project_id, query, limit, prefixes)]


def lexical_scored(
    index_root: str, project_id: str, query: str, limit: int = 20, prefixes: tuple[str, ...] | None = None
) -> list[tuple[dict, float]]:
    """
    Os trechos de ``lexical``, cada um com o BM25 como o FTS5 o devolve: negativo, e quanto menor, melhor. O ``score`` do trecho é
    o oposto arredondado, em que um termo presente em mais da metade dos trechos chega a ``0.0``: quem explica a busca precisa do
    valor que ordenou o canal, não desse.
    """
    tokens = query_terms(query)
    if not tokens:
        return []
    path = _index_file(index_root, project_id)
    if not path.exists():
        return []
    match = " OR ".join(_match_term(token) for token in tokens)
    # O id do trecho começa pelo caminho do documento (``caminho#âncora``).
    scope, scoped = _scope("f.chunk_id", prefixes)
    with _session(path) as conn:
        try:
            rows = conn.execute(
                f"""
                SELECT f.chunk_id, snippet(chunks_fts, 0, '', '', '…', 12), {_BM25}
                FROM chunks_fts f
                WHERE chunks_fts MATCH ? AND f.project_id = ?{scope}
                ORDER BY {_BM25}
                LIMIT ?
                """,
                (match, project_id, *scoped, limit),
            ).fetchall()
        except sqlite3.OperationalError as ex:
            raise KnowledgeError("consulta inválida") from ex
        return [(_hit(conn, chunk_id, round(-float(score), 4), excerpt), float(score)) for chunk_id, excerpt, score in rows]


def symbols(
    index_root: str,
    project_id: str,
    names: list[str],
    limit: int = 20,
    stems: list[str] | tuple[str, ...] | None = None,
    prefixes: tuple[str, ...] | None = None,
) -> list[dict]:
    """Trechos que declaram exatamente um dos nomes, ou o membro final de um nome qualificado (Charge em X.Charge).

    ``stems`` (ex.: ``forecast`` vindo do glossário pt↔en) acha tipos cujo nome contém o radical
    (``ForecastCalculator``), com pontuação menor que o match exato.
    """
    wanted = [name.lower() for name in names if name]
    stem_list = [stem.lower() for stem in (stems or ()) if len(stem) >= 4]
    if not wanted and not stem_list:
        return []
    path = _index_file(index_root, project_id)
    if not path.exists():
        return []
    scope, scoped = _scope("path", prefixes)
    with _session(path) as conn:
        ranked: dict[str, int] = {}
        if wanted:
            marks = ",".join("?" for _ in wanted)
            for chunk_id, exact in conn.execute(
                f"""
                SELECT chunk_id, MIN(CASE WHEN name IN ({marks}) THEN 0 ELSE 1 END) AS exact
                FROM symbols
                WHERE (name IN ({marks}) OR tail IN ({marks})){scope}
                GROUP BY chunk_id
                """,
                (*wanted, *wanted, *wanted, *scoped),
            ):
                ranked[chunk_id] = min(ranked.get(chunk_id, exact), exact)
        for stem in stem_list:
            pattern = f"%{stem.replace('\\', '\\\\').replace('%', '\\%').replace('_', '\\_')}%"
            for (chunk_id,) in conn.execute(
                f"SELECT DISTINCT chunk_id FROM symbols WHERE name LIKE ? ESCAPE '\\'{scope} LIMIT ?",
                (pattern, *scoped, limit * 2),
            ):
                ranked.setdefault(chunk_id, 2)
        ordered = sorted(ranked.items(), key=lambda item: (item[1], item[0]))[:limit]
        return [_hit(conn, chunk_id, _SYMBOL_SCORES[exact], None) for chunk_id, exact in ordered]


# Um termo que está em mais que esta parte dos trechos não separa nada; abaixo de ``VOCABULARY_FLOOR`` trechos o índice é pequeno demais para o corte.
VOCABULARY_SHARE = 0.1
VOCABULARY_FLOOR = 8
VOCABULARY_PER_STEM = 6


def vocabulary(
    index_root: str, project_id: str, stems: list[str] | tuple[str, ...], per_stem: int = VOCABULARY_PER_STEM
) -> dict[str, list[str]]:
    """
    Para cada radical, os termos que o projeto tem nos nomes (símbolos e títulos, a coluna ``terms``) e que começam por ele, os mais
    frequentes primeiro: ``cancel`` acha ``cancellation`` e ``ordercancellation``. É a ponte do glossário genérico com o código de
    um projeto: o radical que o projeto não usa volta vazio, e o corpo dos trechos, onde o português dos comentários e dos logs
    mora, nunca entra. Termo em mais de ``VOCABULARY_SHARE`` dos trechos fica de fora.
    """
    found: dict[str, list[str]] = {stem: [] for stem in stems}
    path = _index_file(index_root, project_id)
    if not stems or not path.exists():
        return found
    with _session(path) as conn:
        total = conn.execute("SELECT count(*) FROM chunks").fetchone()[0]
        ceiling = max(VOCABULARY_FLOOR, int(total * VOCABULARY_SHARE))
        conn.execute("CREATE VIRTUAL TABLE IF NOT EXISTS temp.terms_vocabulary USING fts5vocab(main, chunks_fts, col)")
        for stem in stems:
            lowered = stem.lower()
            if not lowered.isalnum():
                continue
            rows = conn.execute(
                "SELECT term FROM temp.terms_vocabulary WHERE col = 'terms' AND term >= ? AND term < ? AND doc <= ? ORDER BY doc DESC, term LIMIT ?",
                (lowered, lowered + "\U0010ffff", ceiling, per_stem),
            ).fetchall()
            found[stem] = [term for (term,) in rows]
    return found


def symbol_tier(score: float) -> str:
    """O nível em que o canal de símbolos achou o trecho, a partir do ``score`` que ``symbols`` põe nele."""
    return SYMBOL_TIERS[_SYMBOL_SCORES.index(score)]


def _scope(column: str, prefixes: tuple[str, ...] | None) -> tuple[str, list]:
    """
    O filtro fica no SQL, antes do limite: num projeto com milhares de trechos de código, filtrar depois deixaria de fora os
    poucos documentos do prefixo pedido. Sem prefixos, nada é filtrado; com a lista vazia, nada passa.
    """
    if prefixes is None:
        # Os commits só entram numa busca que os pede (``touching``): numa busca comum, a mensagem de um commit tiraria o trecho do arquivo.
        return f" AND substr({column}, 1, ?) <> ?", [len(ACTIVITY_PREFIX), ACTIVITY_PREFIX]
    if not prefixes:
        return " AND 0", []
    clause = " OR ".join(f"substr({column}, 1, ?) = ?" for _ in prefixes)
    return f" AND ({clause})", [value for prefix in prefixes for value in (len(prefix), prefix)]


def search(index_root: str, project_id: str, goal: str, limit: int = 5) -> list[dict]:
    """Só a busca lexical; a recuperação completa (com símbolos e fusão) fica em ``knowledge.retrieval``."""
    return lexical(index_root, project_id, goal, limit)


def chunk_body(index_root: str, project_id: str, chunk_id: str) -> str | None:
    path = _index_file(index_root, project_id)
    if not path.exists():
        return None
    with _session(path) as conn:
        row = conn.execute("SELECT body FROM chunks WHERE chunk_id = ?", (chunk_id,)).fetchone()
    return row[0] if row else None


def leading(index_root: str, project_id: str, path: str) -> dict | None:
    """O trecho que apresenta o arquivo: a primeira declaração dele, ou o primeiro trecho quando não há declaração."""
    file = _index_file(index_root, project_id)
    if not file.exists():
        return None
    with _session(file) as conn:
        row = conn.execute(
            "SELECT chunk_id FROM chunks WHERE path = ? ORDER BY kind IN ('header', 'paragraph'), start_line, chunk_id LIMIT 1", (path,)
        ).fetchone()
        return _hit(conn, row[0], 0.0, None) if row else None


def chunk_bodies(index_root: str, project_id: str, chunk_ids: list[str]) -> dict[str, str]:
    """Numa sessão só: a busca precisa de todos os candidatos, e uma conexão por trecho era o N+1."""
    ids = list(dict.fromkeys(chunk_ids))
    path = _index_file(index_root, project_id)
    if not ids or not path.exists():
        return {}
    bodies: dict[str, str] = {}
    with _session(path) as conn:
        for start in range(0, len(ids), 500):
            batch = ids[start : start + 500]
            marks = ",".join("?" * len(batch))
            for chunk_id, body in conn.execute(f"SELECT chunk_id, body FROM chunks WHERE chunk_id IN ({marks})", batch):
                bodies[chunk_id] = body
    return bodies


# Stopwords em português (e um pouco de inglês) que inchavam o OR do FTS e empurravam o trecho certo para fora do topo.
_STOPWORDS = frozenset({
    "como", "onde", "quais", "qual", "para", "pelo", "pela", "pelos", "pelas", "uma", "uns", "umas",
    "este", "esta", "estes", "estas", "esse", "essa", "esses", "essas", "isto", "isso", "aqui", "ali",
    "deste", "desta", "desse", "dessa", "neste", "nesta", "nesse", "nessa", "sobre", "entre", "quando",
    "quanto", "quanta", "ainda", "depois", "antes", "cada", "todo", "toda", "todos", "todas", "mais",
    "menos", "muito", "muita", "pouco", "sendo", "serem", "estar", "tambem", "apenas", "assim", "desde",
    "porque", "that", "with", "from", "this", "have", "been", "were", "what", "when", "where", "which",
})


def query_terms(query: str) -> list[str]:
    tokens: list[str] = []
    for token in _TOKEN.findall(query or ""):
        # Palavras curtas só entram se forem sigla ou identificador (RRF, Pix, v2); "de", "o", "que" ficam de fora.
        if len(token) < 4 and not any(char.isupper() or char.isdigit() for char in token):
            continue
        lowered = token.lower()
        if lowered in _STOPWORDS:
            continue
        if lowered not in tokens:
            tokens.append(lowered)
        if len(tokens) == 12:
            break
    return tokens


def _match_term(token: str) -> str:
    """
    O índice não tem radical: "trechos" não achava "trecho". Plural vira prefixo do singular ("trecho"*), que acha as duas
    formas; o resto continua exato. Só ``s`` e ``es`` finais, que valem para o português e o inglês sem errar muito.
    """
    stem = _singular(token)
    return f'"{stem}"*' if stem != token else f'"{token}"'


def _singular(token: str) -> str:
    if len(token) < 5 or not token.endswith("s") or token.endswith("ss"):
        return token
    if token.endswith("es") and token[-3] in "rzl":
        return token[:-2]
    return token[:-1]


def identifier_parts(name: str) -> list[str]:
    return [part.lower() for part in _CAMEL.split(name) if len(part) >= 2]


def _hit(conn: sqlite3.Connection, chunk_id: str, score: float, excerpt: str | None) -> dict:
    row = conn.execute(
        """
        SELECT c.path, c.content_hash, c.kind, c.heading, c.start_line, c.body, d.language, d.module, d.version, d.technologies
        FROM chunks c JOIN documents d ON d.path = c.path
        WHERE c.chunk_id = ?
        """,
        (chunk_id,),
    ).fetchone()
    path, digest, kind, heading, start_line, body, language, module, version, technologies = row
    return {
        "documentId": path,
        "chunkId": chunk_id,
        "filePath": path,
        "hash": digest,
        "score": score,
        "excerpt": (excerpt if excerpt is not None else body)[:160],
        "kind": kind,
        "heading": heading,
        "startLine": start_line,
        "language": language,
        "module": module,
        "documentVersion": version,
        "technologies": [item for item in technologies.split(",") if item],
    }


def _source(item: object) -> dict | None:
    if not isinstance(item, dict):
        return None
    path = item.get("path")
    digest = item.get("hash")
    if not isinstance(path, str) or not isinstance(digest, str) or not _HASH.match(digest) or not _allowed(path):
        return None
    source = {"path": path, "hash": digest}
    text = item.get("text")
    if isinstance(text, str) and text.strip() and "\0" not in text:
        source["text"] = text[:MAX_TEXT_CHARS]
    touches = item.get("touches")
    if isinstance(touches, list):
        source["touches"] = [path for path in touches if isinstance(path, str) and path][:200]
    for kind in LINK_KINDS:
        targets = item.get(kind)
        if isinstance(targets, list):
            source[kind] = [path for path in targets if isinstance(path, str) and path][:200]
    return source


def _allowed(path: str) -> bool:
    if not path or path.startswith(("/", "\\")) or "\\" in path or ".." in path.split("/"):
        return False
    parts = [part for part in path.split("/") if part]
    if not parts or any(part.lower() in _BLOCKED_DIRS for part in parts):
        return False
    name = parts[-1].lower()
    if name == ".env" or name.startswith(".env.") or name.endswith((".pem", ".key", ".p12", ".pfx", ".png", ".exe", ".dll")):
        return False
    return True


def _index_file(index_root: str, project_id: str) -> Path:
    if not isinstance(project_id, str) or not _PROJECT_ID.match(project_id):
        raise KnowledgeError("projeto inválido")
    if not isinstance(index_root, str) or not index_root:
        raise KnowledgeError("índice inválido")
    root = Path(index_root).resolve()
    target = (root / "projects" / project_id / "knowledge").resolve()
    if target.parent.parent != root / "projects":
        raise KnowledgeError("índice inválido")
    return target / "index.sqlite"


def _prepare_for_write(index_root: str, path: Path) -> None:
    """Só quem grava cria a pasta do projeto e remove o índice antigo; consultar nunca mexe no disco."""
    try:
        path.parent.mkdir(parents=True, exist_ok=True)
        _drop_legacy(Path(index_root).resolve(), path.parent.parent.name)
    except OSError as ex:
        raise KnowledgeError("índice indisponível") from ex


def _drop_legacy(root: Path, project_id: str) -> None:
    """O índice da versão anterior ficava em <raiz>/<projectId>/index.sqlite; é reconstruível, então só é apagado."""
    legacy = root / project_id / "index.sqlite"
    if legacy.is_file():
        legacy.unlink(missing_ok=True)
        try:
            legacy.parent.rmdir()
        except OSError:
            pass


def _guard(path: Path) -> threading.Lock:
    key = str(path)
    with _locks_guard:
        lock = _locks.get(key)
        if lock is None:
            lock = threading.Lock()
            _locks[key] = lock
        return lock


@contextmanager
def _session(path: Path):
    """Falha de disco ou de SQLite (arquivo corrompido, banco travado) sai como `KnowledgeError`, que quem consulta sabe degradar."""
    try:
        with _guard(path):
            conn = sqlite3.connect(path)
            try:
                _ensure(conn)
                yield conn
                conn.commit()
            finally:
                conn.close()
    except (sqlite3.Error, OSError) as ex:
        raise KnowledgeError("índice indisponível") from ex


_SCHEMA = """
        CREATE TABLE IF NOT EXISTS documents (
            path TEXT PRIMARY KEY,
            content_hash TEXT NOT NULL,
            version INTEGER NOT NULL,
            language TEXT NOT NULL,
            module TEXT NOT NULL,
            indexed_at TEXT NOT NULL,
            technologies TEXT NOT NULL DEFAULT ''
        );
        CREATE TABLE IF NOT EXISTS chunks (
            chunk_id TEXT PRIMARY KEY,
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
        CREATE TABLE IF NOT EXISTS edges (
            source TEXT NOT NULL,
            kind TEXT NOT NULL,
            target TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS edges_source ON edges(source);
        CREATE INDEX IF NOT EXISTS edges_target ON edges(target);
        CREATE TABLE IF NOT EXISTS scopes (
            path TEXT NOT NULL,
            namespace TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS scopes_path ON scopes(path);
        CREATE TABLE IF NOT EXISTS index_meta (
            key TEXT PRIMARY KEY,
            value TEXT NOT NULL
        );
        """


def _ensure(conn: sqlite3.Connection) -> None:
    version = conn.execute("PRAGMA user_version").fetchone()[0]
    if version == SCHEMA_VERSION:
        conn.executescript(_SCHEMA)
        return
    # Num índice novo cada instrução do esquema, fora de uma transação, grava e sincroniza o disco por conta própria: medido, 250 ms contra
    # 20 ms numa máquina local, e segundos num runner de disco lento, tempo que a execução do fluxo gasta do seu limite. Numa transação só, o disco é
    # sincronizado uma vez.
    drops = "".join(f"DROP TABLE IF EXISTS {table};" for table in ("documents", "chunks", "chunks_fts", "symbols", "provides", "edges", "scopes", "index_meta"))
    conn.executescript(f"BEGIN IMMEDIATE;{drops}PRAGMA user_version = {SCHEMA_VERSION};{_SCHEMA}COMMIT;")


def _begin(conn: sqlite3.Connection) -> None:
    # Fora de uma transação, cada SAVEPOINT abria a sua e o RELEASE gravava em disco: uma gravação por documento, e a rodada de 1,5
    # milhão de caracteres levava segundos. Com a transação aberta, a sincronização grava uma vez, no fim. Ela só começa quando há o
    # que gravar: a lista em que nada mudou continua sem pedir a trava de escrita.
    if not conn.in_transaction:
        conn.execute("BEGIN IMMEDIATE")


def _replace(conn: sqlite3.Connection, project_id: str, item: dict, version: int) -> int:
    _delete(conn, item["path"])
    technologies, text = technologies_of(item["path"], item["text"])
    conn.execute(
        "INSERT INTO documents(path, content_hash, version, language, module, indexed_at, technologies) VALUES (?, ?, ?, ?, ?, ?, ?)",
        (item["path"], item["hash"], version, language_of(item["path"]), _module(item["path"]),
         datetime.now(timezone.utc).isoformat(timespec="seconds"), ",".join(technologies)),
    )
    written = 0
    for piece in chunk(item["path"], text):
        chunk_id = f"{item['path']}#{piece.anchor}"
        conn.execute(
            "INSERT INTO chunks(chunk_id, path, content_hash, kind, heading, start_line, body) VALUES (?, ?, ?, ?, ?, ?, ?)",
            (chunk_id, item["path"], item["hash"], piece.kind, piece.heading, piece.start_line, piece.body),
        )
        # 'terms' repete título e símbolos quebrados em palavras (ChargeRecurring -> charge recurring) com peso maior.
        terms = " ".join([piece.heading, *piece.symbols, *(part for name in piece.symbols for part in identifier_parts(name))])
        conn.execute(
            "INSERT INTO chunks_fts(body, terms, chunk_id, project_id) VALUES (?, ?, ?, ?)",
            (piece.body, terms, chunk_id, project_id),
        )
        for name in piece.symbols:
            lowered = name.lower()
            conn.execute(
                "INSERT INTO symbols(name, tail, chunk_id, path) VALUES (?, ?, ?, ?)",
                (lowered, lowered.rsplit(".", 1)[-1], chunk_id, item["path"]),
            )
        written += 1
    # O mapa sai do mesmo texto, no mesmo passo: as linhas são só deste arquivo, e quem liga uma ponta à outra é a consulta.
    relations = extract(item["path"], text)
    conn.executemany("INSERT INTO provides(key, scope, path) VALUES (?, ?, ?)", [(key, scope, item["path"]) for key, scope in relations.provides])
    conn.executemany("INSERT INTO edges(source, kind, target) VALUES (?, ?, ?)", [(item["path"], kind, target) for kind, target in relations.edges])
    conn.executemany("INSERT INTO scopes(path, namespace) VALUES (?, ?)", [(item["path"], namespace) for namespace in relations.scopes])
    # O commit aponta para os arquivos que tocou: o alvo é o caminho cru, que nenhuma chave de ``provides`` usa (todas têm prefixo).
    conn.executemany("INSERT INTO edges(source, kind, target) VALUES (?, ?, ?)", [(item["path"], TOUCHES, target) for target in item.get("touches", ())])
    for kind in LINK_KINDS:
        conn.executemany("INSERT INTO edges(source, kind, target) VALUES (?, ?, ?)", [(item["path"], kind, target) for target in item.get(kind, ())])
    return written


def technologies_of(path: str, text: str) -> tuple[list[str], str]:
    """
    Em Markdown, a linha ``technologies:`` do frontmatter diz a que stacks o documento vale (a pasta Organização usa isso) e
    vira metadado, não texto do trecho. O resto do frontmatter fica como estava; se ele só tinha essa linha, sai inteiro, e as
    linhas viram linhas em branco para os números de linha dos trechos não mudarem.
    """
    if language_of(path) != "markdown":
        return [], text
    block = _FRONTMATTER.match(text)
    found = _TECHNOLOGIES.search(block.group("body")) if block else None
    if block is None or found is None:
        return [], text
    technologies = list(dict.fromkeys(
        value for value in (part.strip().lower() for part in found.group("value").split(",")) if _TECHNOLOGY_ID.match(value)
    ))
    rest = _TECHNOLOGIES.sub("", block.group("body"))
    blank = "\n" * block.group(0).count("\n")
    replaced = blank if not rest.strip() else block.group(0).replace(found.group(0), "")
    return technologies, replaced + text[block.end():]


def _log_skipped(error: BaseException) -> None:
    """Só o tipo e as linhas do código, como o servidor registra falhas: a mensagem do SQLite traz o id, que tem o caminho."""
    frames = "".join(traceback.format_tb(error.__traceback__))
    print(f"[ai] documento fora do índice: {type(error).__name__}\n{frames}", file=sys.stderr, flush=True)


def _delete(conn: sqlite3.Connection, path: str) -> None:
    # O FTS não tem índice por chunk_id: apagar trecho por trecho relia a tabela inteira a cada um, e um arquivo de centenas de trechos
    # levava segundos para ser trocado. Uma passada só por documento, e nenhuma quando o documento é novo.
    if conn.execute("SELECT 1 FROM chunks WHERE path = ? LIMIT 1", (path,)).fetchone():
        conn.execute("DELETE FROM chunks_fts WHERE chunk_id IN (SELECT chunk_id FROM chunks WHERE path = ?)", (path,))
    conn.execute("DELETE FROM symbols WHERE path = ?", (path,))
    conn.execute("DELETE FROM provides WHERE path = ?", (path,))
    conn.execute("DELETE FROM edges WHERE source = ?", (path,))
    conn.execute("DELETE FROM scopes WHERE path = ?", (path,))
    conn.execute("DELETE FROM chunks WHERE path = ?", (path,))
    conn.execute("DELETE FROM documents WHERE path = ?", (path,))


def _module(path: str) -> str:
    parts = path.split("/")
    if len(parts) == 1:
        return ""
    if parts[0] in {"src", "web", "app", "lib", "packages", "apps"} and len(parts) > 2:
        return f"{parts[0]}/{parts[1]}"
    return parts[0]
