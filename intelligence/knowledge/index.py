"""O índice fica fora do projeto e não chama modelo nem embeddings. É reconstruível: se o esquema mudar, ele é apagado e o
motor reenvia os textos.
"""

from __future__ import annotations

import json
import re
import sqlite3
import sys
import traceback
from datetime import datetime, timezone

from knowledge import code_language as language_estimate
from knowledge import external_rows, graph_rows, metrics_rows, modules, store, surface_rows, timeline
from knowledge.analysis import cache
from knowledge.chunking import MAX_CHUNKS, chunk, language_of
from knowledge.extract import extract, fingerprint
from knowledge.extract.manifest import is_manifest
from knowledge.store import KnowledgeError

# O mesmo teto do motor (KnowledgeSources.MaxChars), para quem chama sem passar por ele.
MAX_TEXT_CHARS = 400_000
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
# Quantos documentos um ``sync`` extrai de novo porque o extrator da linguagem mudou (mesmo texto, regras novas). O limite evita que a
# primeira atualização depois de uma versão nova segure a trava do índice por minutos num projeto grande. O que passa do limite fica
# pendente, e o motor chama de novo.
REEXTRACT_BATCH = 500
# O ``manifest`` acrescenta isto ao hash de um documento extraído por um extrator antigo. Não é hexadecimal: nunca bate com o hash de arquivo.
STALE_MARK = "!reextract"
# Pesos das colunas do FTS no BM25, na ordem em que a tabela as declara: o corpo do trecho e os termos (título e símbolos).
BM25_WEIGHTS = {"body": 1.0, "terms": 3.0}
_BM25 = f"bm25(chunks_fts, {BM25_WEIGHTS['body']}, {BM25_WEIGHTS['terms']})"
# Do melhor para o pior: o nome inteiro, o membro final de um nome qualificado, um nome que contém o radical do glossário.
SYMBOL_TIERS = ("exact", "tail", "stem")
_SYMBOL_SCORES = (1.0, 0.5, 0.35)
# Os outros tipos de aresta que um documento do motor aponta (a análise de arquitetura, um pull request, uma execução, uma versão).
VIOLATES = "violates"
LINK_KINDS = (VIOLATES, "changes", "anchors", "includes")
_ACTIVITY_DAY = re.compile(r"^Data: (\d{4}-\d{2}-\d{2}(?:T\d{2}:\d{2}:\d{2}Z)?)$", re.MULTILINE)


def manifest(index_root: str, project_id: str) -> list[dict]:
    """
    O que o índice tem, com o hash de cada documento. Um documento extraído por uma versão antiga dos extratores da linguagem dele sai
    com o hash marcado (``STALE_MARK``): quem compara com o hash do arquivo vê uma diferença e reenvia o texto, que é o que a
    reextração precisa. O hash de verdade é o que vem antes da marca.
    """
    path = store.index_file(index_root, project_id)
    if not path.exists():
        return []
    current: dict[str, str] = {}
    with store.session(path) as conn:
        rows = conn.execute("SELECT path, content_hash, language, extractor_fp FROM documents").fetchall()
    found = []
    for document, digest, language, extracted_with in rows:
        if language not in current:
            current[language] = fingerprint(language)
        stale = not document.startswith(ACTIVITY_PREFIX) and extracted_with != current[language]
        found.append({"path": document, "hash": digest + STALE_MARK if stale else digest})
    return found


def indexed_at(index_root: str, project_id: str, paths: list[str]) -> dict[str, str]:
    """Quando cada documento foi indexado pela última vez (ISO 8601, UTC). Caminho que não está no índice não aparece."""
    wanted = list(dict.fromkeys(paths))
    path = store.index_file(index_root, project_id)
    if not wanted or not path.exists():
        return {}
    found: dict[str, str] = {}
    with store.session(path) as conn:
        for start in range(0, len(wanted), 500):
            batch = wanted[start : start + 500]
            marks = ",".join("?" * len(batch))
            for document, at in conn.execute(f"SELECT path, indexed_at FROM documents WHERE path IN ({marks})", batch):
                found[document] = at
    return found


def sync(
    index_root: str,
    project_id: str,
    sources: list,
    scope: str = "files",
    remove: tuple[str, ...] = (),
    keep: int = 0,
    head: str = "",
    now: datetime | None = None,
) -> dict:
    """
    No escopo ``files`` a lista é a verdade inteira dos documentos que não são commits: o que não vier nela sai. No escopo
    ``activity`` só os commits entram e só saem os pedidos em ``remove``; ``keep``
    apara os mais antigos. Cada escopo nunca toca nos documentos do outro: o histórico do git não é lido por quem monta a lista de
    arquivos, e ela não pode apagá-lo.

    Um ``sync`` que muda o grafo grava uma revisão (``knowledge.timeline``); o que não muda nada não grava nada. ``head`` é o commit
    atual, que o motor ainda não envia (o contrato não tem o campo): sem ele a revisão guarda texto vazio. ``now`` existe para os testes.
    """
    path = store.index_file(index_root, project_id)
    store.prepare_for_write(index_root, path)
    activity = scope == "activity"
    incoming = [_source(item) for item in sources]
    incoming = [item for item in incoming if item is not None and item["path"].startswith(ACTIVITY_PREFIX) == activity]
    with store.session(path) as conn:
        recorder = timeline.Recorder(conn, now)
        # Os documentos do motor (escopo ``activity``) usam só a regra de pasta: nenhum manifesto os alcança.
        module_map = modules.ModuleMap.from_rows([]) if activity else modules.ModuleMap.load(conn)
        started_with = module_map.signature
        known = {
            row[0]: (row[1], row[2], row[3], row[4])
            for row in conn.execute("SELECT path, content_hash, version, language, extractor_fp FROM documents")
            if row[0].startswith(ACTIVITY_PREFIX) == activity
        }
        current_fp: dict[str, str] = {}
        seen: set[str] = set()
        updated = unchanged = pending = reextracted = 0
        problems: list[str] = []
        # Um nome, um título ou um arquivo a mais ou a menos pode mudar a estimativa do idioma do código; um comentário novo num arquivo, não.
        names_moved = False
        for item in incoming:
            seen.add(item["path"])
            previous = known.get(item["path"])
            same = bool(previous) and previous[0] == item["hash"]
            if same and (activity or previous[3] == _fingerprint_of(current_fp, previous[2])):
                unchanged += 1
                continue
            # Mesmo texto, extrator mais novo: só refaz com o texto na mão e dentro do limite do ``sync``; o resto fica como pendente e o
            # próximo ``sync`` continua dali (o ``manifest`` segue marcando o que falta).
            if "text" not in item or (same and reextracted >= REEXTRACT_BATCH):
                pending += 1
                continue
            reextracted += same
            store.begin(conn)
            # Um documento que o banco recusa fica de fora sozinho: desfazer o lote inteiro deixaria o projeto sem índice.
            conn.execute("SAVEPOINT documento")
            mark = recorder.checkpoint()
            names_before = _language_inputs(conn, item["path"]) if previous and not activity else None
            try:
                # Refazer a extração do mesmo texto não é uma nova versão do documento.
                version = (previous[1] + (0 if same else 1)) if previous else 1
                written = _replace(conn, project_id, item, version, recorder, module_map)
            except sqlite3.IntegrityError as ex:
                conn.execute("ROLLBACK TO documento")
                conn.execute("RELEASE documento")
                recorder.restore(mark)
                _log_skipped(ex)
                problems.append(item["path"])
                continue
            conn.execute("RELEASE documento")
            names_moved = names_moved or names_before is None or names_before != _language_inputs(conn, item["path"])
            if is_manifest(item["path"]) and not activity:
                module_map = modules.ModuleMap.load(conn)
            if written == 0:
                problems.append(item["path"])
            updated += 1
        removed = 0
        # No escopo activity só sai o que foi pedido: uma lista de commits é um acréscimo, não a lista inteira.
        explicit = set(remove)
        for old in list(known):
            if old in seen or (activity and old not in explicit):
                continue
            store.begin(conn)
            _delete(conn, old, recorder)
            removed += 1
            names_moved = True
            if is_manifest(old) and not activity:
                module_map = modules.ModuleMap.load(conn)
        if activity and keep > 0:
            removed += _trim_activity(conn, keep, recorder)
        # Um manifesto novo, editado ou removido muda o módulo de arquivos que não foram reindexados: o módulo é refeito para todos.
        reassigned = module_map.signature != started_with
        if reassigned:
            store.begin(conn)
            _reassign_modules(conn, module_map)
        if not activity:
            _refresh_code_language(conn, names_moved, pending)
        # A revisão do grafo só abre quando uma aresta muda, mas a evidência, o módulo, as arestas cortadas e os commits mudam sem ela e entram nas respostas guardadas.
        if updated or removed or reassigned:
            cache.invalidate(conn)
        recorder.finish(head, fingerprint())
        documents = conn.execute("SELECT COUNT(*) FROM documents").fetchone()[0]
        chunks = conn.execute("SELECT COUNT(*) FROM chunks").fetchone()[0]
        orphans = conn.execute("SELECT COUNT(*) FROM documents d WHERE NOT EXISTS (SELECT 1 FROM chunks c WHERE c.path = d.path)").fetchone()[0]
        # O chunking para no teto de trechos por arquivo: quem chegou nele perdeu o fim, e isso precisa aparecer.
        truncated = conn.execute(
            "SELECT COUNT(*) FROM (SELECT path FROM chunks GROUP BY path HAVING COUNT(*) >= ?)", (MAX_CHUNKS,)
        ).fetchone()[0]
        # E o mesmo para as arestas: um arquivo que passou de ``MAX_EDGES`` perdeu as últimas, e quem consome precisa saber.
        edges_cut = conn.execute("SELECT COUNT(*) FROM documents WHERE edges_dropped > 0").fetchone()[0]
    return {
        "updated": updated, "unchanged": unchanged, "removed": removed, "pending": pending,
        "documents": documents, "chunks": chunks, "truncated": truncated, "edgesCut": edges_cut, "valid": not problems and orphans == 0,
    }


def _fingerprint_of(cache: dict[str, str], language: str) -> str:
    if language not in cache:
        cache[language] = fingerprint(language)
    return cache[language]


def _language_inputs(conn: sqlite3.Connection, path: str) -> tuple[frozenset, frozenset]:
    """O que um documento dá à estimativa do idioma (``_estimate_code_language``): os nomes que declara e, em Markdown, os títulos."""
    names = frozenset(name for (name,) in conn.execute("SELECT DISTINCT name FROM symbols WHERE path = ?", (path,)))
    headings = (
        frozenset(heading for (heading,) in conn.execute("SELECT DISTINCT heading FROM chunks WHERE path = ? AND heading <> ''", (path,)))
        if path.lower().endswith(".md") else frozenset()
    )
    return names, headings


_CODE_LANGUAGE = "code_language"
# Guardada quando os nomes mudaram e a estimativa ainda não foi refeita (``_refresh_code_language``).
_CODE_LANGUAGE_STALE = "code_language_stale"


def code_language(index_root: str, project_id: str) -> dict | None:
    """
    O idioma do código do projeto (ver ``knowledge.code_language``), como a última sincronização o guardou. Um índice anterior a esta
    estimativa a calcula na hora, sem gravar: consultar nunca mexe no disco. Sem índice, ``None``.
    """
    path = store.index_file(index_root, project_id)
    if not path.exists():
        return None
    with store.session(path) as conn:
        stored = _stored_code_language(conn)
        return stored if stored is not None else _estimate_code_language(conn)


def _refresh_code_language(conn: sqlite3.Connection, names_moved: bool, pending: int) -> None:
    """
    A estimativa do idioma lê todos os símbolos do índice (cerca de 1,2 s no Spock), então só se refaz quando precisa: quando ainda não
    existe, ou quando os nomes mudaram e a atualização terminou (``pending`` zero). Uma atualização em rodadas (o motor manda o texto aos
    poucos) deixa a marca ``_CODE_LANGUAGE_STALE`` e refaz só na última, no lugar de pagar a leitura inteira a cada rodada; enquanto isso
    quem consulta lê a estimativa que ficou. A lista em que nada mudou continua sem pedir a trava de escrita.
    """
    marked = names_moved or conn.execute("SELECT 1 FROM index_meta WHERE key = ?", (_CODE_LANGUAGE_STALE,)).fetchone() is not None
    if _stored_code_language(conn) is None or (marked and pending == 0):
        store.begin(conn)
        _store_code_language(conn)
        conn.execute("DELETE FROM index_meta WHERE key = ?", (_CODE_LANGUAGE_STALE,))
    elif names_moved:
        store.begin(conn)
        conn.execute("INSERT OR REPLACE INTO index_meta(key, value) VALUES (?, '1')", (_CODE_LANGUAGE_STALE,))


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


def _trim_activity(conn: sqlite3.Connection, keep: int, recorder: timeline.Recorder | None = None) -> int:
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
    store.begin(conn)
    for path in stale:
        _delete(conn, path, recorder)
    return len(stale)


def lexical(index_root: str, project_id: str, query: str, limit: int = 20, prefixes: tuple[str, ...] | None = None) -> list[dict]:
    """``prefixes`` restringe a busca aos documentos cujo caminho começa por um deles (ver ``_scope``)."""
    return [hit for hit, _ in lexical_scored(index_root, project_id, query, limit, prefixes)]


def lexical_scored(
    index_root: str,
    project_id: str,
    query: str,
    limit: int = 20,
    prefixes: tuple[str, ...] | None = None,
    excluded: tuple[str, ...] | None = None,
) -> list[tuple[dict, float]]:
    """
    Os trechos de ``lexical``, cada um com o BM25 como o FTS5 o devolve: negativo, e quanto menor, melhor. O ``score`` do trecho é
    o oposto arredondado, em que um termo presente em mais da metade dos trechos chega a ``0.0``: quem explica a busca precisa do
    valor que ordenou o canal, não desse.
    """
    tokens = query_terms(query)
    if not tokens:
        return []
    path = store.index_file(index_root, project_id)
    if not path.exists():
        return []
    match = " OR ".join(_match_term(token) for token in tokens)
    # O id do trecho começa pelo caminho do documento (``caminho#âncora``).
    scope, scoped = _scope("f.chunk_id", prefixes, excluded)
    with store.session(path) as conn:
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


def lexical_counts(
    index_root: str, project_id: str, query: str, areas: dict[str, tuple[str, ...]], default: str
) -> dict[str, int]:
    """
    Quantos trechos a busca lexical casa em cada área, numa leitura só e sem ordenar por nota: é o mesmo conjunto de ``lexical_scored``
    (a nota só muda a ordem), contado em vez de lido. ``areas`` dá os prefixos de cada área; o que nenhum prefixo reclama conta em ``default``.
    Como ``lexical_scored``, só vale o que o id do trecho (que começa pelo caminho) diz; os commits entram na conta da área deles.
    """
    counts = {name: 0 for name in (default, *areas)}
    tokens = query_terms(query)
    path = store.index_file(index_root, project_id)
    if not tokens or not path.exists():
        return counts
    match = " OR ".join(_match_term(token) for token in tokens)
    whens, params = [], []
    for name, prefixes in areas.items():
        for prefix in prefixes:
            whens.append("WHEN substr(f.chunk_id, 1, ?) = ? THEN ?")
            params += [len(prefix), prefix, name]
    with store.session(path) as conn:
        try:
            rows = conn.execute(
                f"""
                SELECT CASE {" ".join(whens)} ELSE ? END AS area, count(*)
                FROM chunks_fts f
                WHERE chunks_fts MATCH ? AND f.project_id = ?
                GROUP BY area
                """,
                (*params, default, match, project_id),
            ).fetchall()
        except sqlite3.OperationalError as ex:
            raise KnowledgeError("consulta inválida") from ex
    counts.update({area: total for area, total in rows})
    return counts


def symbols(
    index_root: str,
    project_id: str,
    names: list[str],
    limit: int = 20,
    stems: list[str] | tuple[str, ...] | None = None,
    prefixes: tuple[str, ...] | None = None,
    excluded: tuple[str, ...] | None = None,
) -> list[dict]:
    """Trechos que declaram exatamente um dos nomes, ou o membro final de um nome qualificado (Charge em X.Charge).

    ``stems`` (ex.: ``forecast`` vindo do glossário pt↔en) acha tipos cujo nome contém o radical
    (``ForecastCalculator``), com pontuação menor que o match exato.
    """
    wanted = [name.lower() for name in names if name]
    stem_list = [stem.lower() for stem in (stems or ()) if len(stem) >= 4]
    if not wanted and not stem_list:
        return []
    path = store.index_file(index_root, project_id)
    if not path.exists():
        return []
    scope, scoped = _scope("path", prefixes, excluded)
    with store.session(path) as conn:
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
    path = store.index_file(index_root, project_id)
    if not stems or not path.exists():
        return found
    with store.session(path) as conn:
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


def _scope(column: str, prefixes: tuple[str, ...] | None, excluded: tuple[str, ...] | None = None) -> tuple[str, list]:
    """
    O filtro fica no SQL, antes do limite: num projeto com milhares de trechos de código, filtrar depois deixaria de fora os
    poucos documentos do prefixo pedido. Sem prefixos, nada é filtrado; com a lista vazia, nada passa.

    ``excluded`` é o inverso: tudo menos os documentos que começam por um desses prefixos (os arquivos do projeto, quando outras áreas
    ficam de fora). Quando é dado, vale no lugar da exclusão padrão dos commits: quem pede a área de commits junto com os arquivos os recebe.
    """
    if prefixes is None:
        skipped = (ACTIVITY_PREFIX,) if excluded is None else tuple(dict.fromkeys(excluded))
        if not skipped:
            return "", []
        clause = " AND ".join(f"substr({column}, 1, ?) <> ?" for _ in skipped)
        return f" AND {clause}", [value for prefix in skipped for value in (len(prefix), prefix)]
    if not prefixes:
        return " AND 0", []
    clause = " OR ".join(f"substr({column}, 1, ?) = ?" for _ in prefixes)
    return f" AND ({clause})", [value for prefix in prefixes for value in (len(prefix), prefix)]


def search(index_root: str, project_id: str, goal: str, limit: int = 5) -> list[dict]:
    """Só a busca lexical; a recuperação completa (com símbolos e fusão) fica em ``knowledge.retrieval``."""
    return lexical(index_root, project_id, goal, limit)


def chunk_body(index_root: str, project_id: str, chunk_id: str) -> str | None:
    path = store.index_file(index_root, project_id)
    if not path.exists():
        return None
    with store.session(path) as conn:
        row = conn.execute("SELECT body FROM chunks WHERE chunk_id = ?", (chunk_id,)).fetchone()
    return row[0] if row else None


def leading(index_root: str, project_id: str, path: str) -> dict | None:
    """O trecho que apresenta o arquivo: a primeira declaração dele, ou o primeiro trecho quando não há declaração."""
    file = store.index_file(index_root, project_id)
    if not file.exists():
        return None
    with store.session(file) as conn:
        row = conn.execute(
            "SELECT chunk_id FROM chunks WHERE path = ? ORDER BY kind IN ('header', 'paragraph'), start_line, chunk_id LIMIT 1", (path,)
        ).fetchone()
        return _hit(conn, row[0], 0.0, None) if row else None


def chunk_bodies(index_root: str, project_id: str, chunk_ids: list[str]) -> dict[str, str]:
    """Numa sessão só: a busca precisa de todos os candidatos, e uma conexão por trecho era o N+1."""
    ids = list(dict.fromkeys(chunk_ids))
    path = store.index_file(index_root, project_id)
    if not ids or not path.exists():
        return {}
    bodies: dict[str, str] = {}
    with store.session(path) as conn:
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


def _replace(
    conn: sqlite3.Connection, project_id: str, item: dict, version: int, recorder: timeline.Recorder | None = None,
    module_map: modules.ModuleMap | None = None,
) -> int:
    previous = _delete(conn, item["path"])
    technologies, text = technologies_of(item["path"], item["text"])
    module = module_map.module_of(item["path"]) if module_map is not None else modules.folder_module(item["path"])
    # A extração vem antes da linha do documento porque as arestas que o corte tirou ficam nela.
    relations = extract(item["path"], text)
    conn.execute(
        "INSERT INTO documents(path, content_hash, version, language, module, indexed_at, technologies, edges_dropped, extractor_fp) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)",
        (item["path"], item["hash"], version, language_of(item["path"]), module,
         datetime.now(timezone.utc).isoformat(timespec="seconds"), ",".join(technologies), relations.dropped,
         fingerprint(language_of(item["path"]))),
    )
    written = 0
    for piece in chunk(item["path"], text):
        chunk_id = f"{item['path']}#{piece.anchor}"
        chunk_no = conn.execute(
            "INSERT INTO chunks(chunk_id, path, content_hash, kind, heading, start_line, body) VALUES (?, ?, ?, ?, ?, ?, ?)",
            (chunk_id, item["path"], item["hash"], piece.kind, piece.heading, piece.start_line, piece.body),
        ).lastrowid
        # 'terms' repete título e símbolos quebrados em palavras (ChargeRecurring -> charge recurring) com peso maior.
        terms = " ".join([piece.heading, *piece.symbols, *(part for name in piece.symbols for part in identifier_parts(name))])
        conn.execute(
            "INSERT INTO chunks_fts(rowid, body, terms, chunk_id, project_id) VALUES (?, ?, ?, ?, ?)",
            (chunk_no, piece.body, terms, chunk_id, project_id),
        )
        for name in piece.symbols:
            lowered = name.lower()
            conn.execute(
                "INSERT INTO symbols(name, tail, chunk_id, path) VALUES (?, ?, ?, ?)",
                (lowered, lowered.rsplit(".", 1)[-1], chunk_id, item["path"]),
            )
        written += 1
    # O mapa sai do mesmo texto, no mesmo passo: as linhas são só deste arquivo, e quem liga uma ponta à outra é a consulta.
    conn.executemany("INSERT INTO provides(key, scope, path) VALUES (?, ?, ?)", [(key, scope, item["path"]) for key, scope in relations.provides])
    conn.executemany("INSERT INTO scopes(path, namespace) VALUES (?, ?)", [(item["path"], namespace) for namespace in relations.scopes])
    # O commit aponta para os arquivos que tocou: o alvo é o caminho cru, que nenhuma chave de ``provides`` usa (todas têm prefixo).
    by_path = [(TOUCHES, target) for target in item.get("touches", ())]
    by_path += [(kind, target) for kind in LINK_KINDS for target in item.get(kind, ())]
    # As arestas saem dos mesmos dados, no mesmo passo e na mesma transação (ver ``graph_rows``).
    graph_rows.write(conn, item["path"], language_of(item["path"]), module, relations, by_path, text, previous, recorder)
    metrics_rows.write(conn, item["path"], relations.metrics)
    surface_rows.write(conn, item["path"], relations.surface)
    external_rows.write(conn, item["path"], relations.external)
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


def _delete(conn: sqlite3.Connection, path: str, recorder: timeline.Recorder | None = None) -> timeline.Previous:
    """Quem apaga um documento de vez passa o ``recorder`` (as arestas dele saem da linha do tempo); quem vai regravá-lo guarda o devolvido."""
    # O FTS não tem índice por chunk_id (``UNINDEXED``): apagar por ele relia a tabela inteira a cada documento (cerca de 57 ms no Spock).
    # O trecho entra no FTS com o ``rowid`` igual ao ``chunk_no``, e por ele o apagamento é uma busca direta.
    conn.execute("DELETE FROM chunks_fts WHERE rowid IN (SELECT chunk_no FROM chunks WHERE path = ?)", (path,))
    conn.execute("DELETE FROM symbols WHERE path = ?", (path,))
    conn.execute("DELETE FROM provides WHERE path = ?", (path,))
    conn.execute("DELETE FROM scopes WHERE path = ?", (path,))
    previous = timeline.previous_of(conn, path)
    graph_rows.delete(conn, path)
    metrics_rows.delete(conn, path)
    surface_rows.delete(conn, path)
    external_rows.delete(conn, path)
    conn.execute("DELETE FROM chunks WHERE path = ?", (path,))
    conn.execute("DELETE FROM documents WHERE path = ?", (path,))
    if recorder is not None:
        recorder.removed(path, previous)
    return previous


def _reassign_modules(conn: sqlite3.Connection, module_map: modules.ModuleMap) -> None:
    """O módulo de cada arquivo de acordo com os manifestos de agora, no documento e nos nós dele; só grava o que mudou."""
    for path, current in conn.execute("SELECT path, module FROM documents WHERE substr(path, 1, 1) <> '@'").fetchall():
        found = module_map.module_of(path)
        if found != current:
            conn.execute("UPDATE documents SET module = ? WHERE path = ?", (found, path))
            conn.execute("UPDATE nodes SET module_id = ? WHERE file = ?", (found, path))
