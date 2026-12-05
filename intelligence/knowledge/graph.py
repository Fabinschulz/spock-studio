"""A consulta do mapa estrutural: liga o que um arquivo procura (``edges``) a quem oferece (``provides``).

A ligação é feita aqui, e não na indexação, porque depende dos outros arquivos: um arquivo novo pode passar a responder por
uma chave que outro já procurava, sem que esse outro seja reindexado. Uma relação só sai quando a regra da linguagem a
prova; na dúvida (dois arquivos respondem pela mesma chave e nada desempata), não sai.
"""

from __future__ import annotations

import sqlite3

from knowledge import index
from knowledge.chunking import is_test_path
from knowledge.structure import IMPORTS, TESTS, UNMAPPED_EXTENSIONS, USES

OUT = "out"
IN = "in"
_BATCH = 300
# Um tipo usado pelo projeto inteiro tem milhares de dependentes; quem pergunta por vizinhos quer os primeiros, não todos.
MAX_INCOMING = 200


def related(index_root: str, project_id: str, paths: list[str]) -> dict[str, dict[str, str]]:
    """Do que cada arquivo depende: ``{arquivo: {dependência: tipo da relação}}``. Arquivo sem relação provada não aparece."""
    wanted = list(dict.fromkeys(paths))
    file = index._index_file(index_root, project_id)
    if not wanted or not file.exists():
        return {}
    with index._session(file) as conn:
        return _outgoing(conn, wanted)


def neighbors(index_root: str, project_id: str, path: str, limit: int = 50) -> list[dict]:
    """
    Os vizinhos de um salto: de quem o arquivo depende (``out``) e quem depende dele (``in``). Um teste que depende de um
    arquivo de produção sai como ``tests``.
    """
    file = index._index_file(index_root, project_id)
    if not file.exists():
        return []
    with index._session(file) as conn:
        found = [_neighbor(path, target, kind, OUT) for target, kind in _outgoing(conn, [path]).get(path, {}).items()]
        found += [_neighbor(source, path, kind, IN) for source, kind in _incoming(conn, path).items()]
    found.sort(key=lambda item: (item["direction"] != OUT, item["kind"], item["path"]))
    return found[:limit]


def dependents(index_root: str, project_id: str, path: str, kind: str | None = None) -> list[str]:
    """Quem depende do arquivo; com ``kind='tests'``, só os testes dele."""
    return [item["path"] for item in neighbors(index_root, project_id, path, MAX_INCOMING)
            if item["direction"] == IN and (kind is None or item["kind"] == kind)]


def pairs(index_root: str, project_id: str, path: str) -> list[str]:
    """Os testes que levam o nome do arquivo e dependem dele: o par de um para um, não todo teste que o importa."""
    file = index._index_file(index_root, project_id)
    if not file.exists():
        return []
    with index._session(file) as conn:
        return sorted(source for source, kind in _incoming(conn, path).items() if kind == TESTS)


# Um módulo grande tem arquivos demais para ler um a um: o foco olha os primeiros e diz que cortou.
MAX_MEMBERS = 200
MAX_AROUND = 24


def around(index_root: str, project_id: str, path: str, limit: int = MAX_AROUND) -> dict:
    """
    O que liga um arquivo ou uma pasta (módulo) ao resto do projeto: quem depende dele (``in``) e do que ele depende (``out``), sempre do lado
    de fora da pasta. Cada vizinho sai uma vez, com quantos arquivos do módulo falam com ele (``via``). Só lê o índice.
    """
    file = index._index_file(index_root, project_id)
    empty = {"members": 0, "truncated": False, "relations": [], "indexedAt": None}
    if not path or not file.exists():
        return empty
    folder = path.rstrip("/") + "/"
    with index._session(file) as conn:
        found = [row for row in conn.execute(
            "SELECT path, indexed_at FROM documents WHERE path = ? OR substr(path, 1, ?) = ? ORDER BY path", (path, len(folder), folder),
        )]
        if not found:
            return empty
        members = [row[0] for row in found if not row[0].startswith("@")]
        if not members:
            return empty
        truncated = len(members) > MAX_MEMBERS
        members = members[:MAX_MEMBERS]
        inside = set(members)
        merged: dict[tuple[str, str, str], int] = {}
        for source, targets in _outgoing(conn, members).items():
            for target, kind in targets.items():
                if target not in inside:
                    key = (target, kind, OUT)
                    merged[key] = merged.get(key, 0) + 1
        for member in members:
            for source, kind in _incoming(conn, member).items():
                if source not in inside:
                    key = (source, TESTS if is_test_path(source) and not is_test_path(member) else kind, IN)
                    merged[key] = merged.get(key, 0) + 1
    relations = [{"path": target, "kind": kind, "direction": direction, "via": via} for (target, kind, direction), via in merged.items()]
    relations.sort(key=lambda item: (item["direction"] != IN, item["kind"] != TESTS, -item["via"], item["path"]))
    return {
        "members": len(members), "truncated": truncated, "relations": relations[: max(1, limit)],
        "indexedAt": min(row[1] for row in found if not row[0].startswith("@")),
    }


def stats(index_root: str, project_id: str) -> dict:
    file = index._index_file(index_root, project_id)
    if not file.exists():
        return {"edges": 0, "provides": 0}
    with index._session(file) as conn:
        return {
            "edges": conn.execute("SELECT COUNT(*) FROM edges").fetchone()[0],
            "provides": conn.execute("SELECT COUNT(*) FROM provides").fetchone()[0],
        }


def depends(index_root: str, project_id: str, paths: list[str], limit: int = 30) -> dict[str, list[dict]]:
    """
    Do que cada arquivo depende, com o hash que o índice guarda de cada dependência. Quem compara esse hash com o arquivo de hoje
    sabe que a dependência mudou depois da indexação, sem reindexar nada: o que se escreveu sobre quem a usa pode estar velho.
    """
    wanted = list(dict.fromkeys(paths))
    file = index._index_file(index_root, project_id)
    if not wanted or not file.exists():
        return {}
    found: dict[str, list[dict]] = {}
    with index._session(file) as conn:
        outgoing = _outgoing(conn, wanted)
        targets = sorted({target for deps in outgoing.values() for target in deps})
        hashes = _hashes(conn, targets)
        for source, deps in outgoing.items():
            items = [{"path": target, "kind": kind, "hash": hashes[target]} for target, kind in sorted(deps.items()) if target in hashes]
            if items:
                found[source] = items[:limit]
    return found


def summary(index_root: str, project_id: str) -> dict:
    """
    As contagens do mapa para a tela: arquivos, relações já ligadas por tipo, linguagens que o índice guarda mas não sabe mapear,
    arquivos cujos dependentes passam do corte e o que o histórico do git trouxe (commits e arestas commit para arquivo).
    """
    file = index._index_file(index_root, project_id)
    empty = {
        "files": 0, "relations": {IMPORTS: 0, USES: 0, TESTS: 0}, "unmapped": [], "dependentsCut": 0, "commits": 0, "touches": 0,
        "links": {kind: 0 for kind in index.LINK_KINDS}, "runs": 0, "reviews": 0, "releases": 0,
    }
    if not file.exists():
        return empty
    with index._session(file) as conn:
        documents = conn.execute("SELECT path, language FROM documents").fetchall()
        files = [(path, language) for path, language in documents if not path.startswith("@")]
        relations = {IMPORTS: 0, USES: 0, TESTS: 0}
        paths = [path for path, _ in files]
        for start in range(0, len(paths), _BATCH):
            for targets in _outgoing(conn, paths[start : start + _BATCH]).values():
                for kind in targets.values():
                    relations[kind] = relations.get(kind, 0) + 1
        unmapped: dict[str, int] = {}
        for path, language in files:
            name = UNMAPPED_EXTENSIONS.get(path.rsplit(".", 1)[-1].lower()) if language == "text" and "." in path else None
            if name:
                unmapped[name] = unmapped.get(name, 0) + 1
        return {
            "files": len(files),
            "relations": relations,
            "unmapped": [{"language": name, "files": count} for name, count in sorted(unmapped.items(), key=lambda item: (-item[1], item[0]))],
            "dependentsCut": _cut(conn),
            "commits": sum(1 for path, _ in documents if path.startswith(index.ACTIVITY_PREFIX)),
            "touches": conn.execute("SELECT COUNT(*) FROM edges WHERE kind = ?", (index.TOUCHES,)).fetchone()[0],
            # As arestas que os documentos do motor trazem (violação, pull request, execução ou revisão, versão) e quantos há de cada um.
            "links": {kind: conn.execute("SELECT COUNT(*) FROM edges WHERE kind = ?", (kind,)).fetchone()[0] for kind in index.LINK_KINDS},
            "runs": sum(1 for path, _ in documents if path.startswith("@run/")),
            "reviews": sum(1 for path, _ in documents if path.startswith("@review/")),
            "releases": sum(1 for path, _ in documents if path.startswith("@release/")),
        }


def _cut(conn: sqlite3.Connection) -> int:
    """Quantos arquivos têm dependentes demais: ``dependents`` e ``neighbors`` mostram só os primeiros ``MAX_INCOMING``."""
    sources = {key: count for key, count in conn.execute("SELECT target, COUNT(DISTINCT source) FROM edges GROUP BY target")}
    cut = 0
    for path, keys in _keys_by_path(conn).items():
        # Chave a chave a conta é um teto (o mesmo dependente pode citar duas chaves): só confirma de verdade quem passa dele.
        if sum(sources.get(key, 0) for key in keys) < MAX_INCOMING:
            continue
        marks = ",".join("?" * len(keys))
        distinct = conn.execute(f"SELECT COUNT(DISTINCT source) FROM edges WHERE target IN ({marks}) AND source <> ?", (*keys, path)).fetchone()[0]
        cut += distinct >= MAX_INCOMING
    return cut


def _keys_by_path(conn: sqlite3.Connection) -> dict[str, list[str]]:
    keys: dict[str, list[str]] = {}
    for path, key in conn.execute("SELECT DISTINCT path, key FROM provides WHERE path NOT LIKE '@%'"):
        keys.setdefault(path, []).append(key)
    return keys


def _hashes(conn: sqlite3.Connection, paths: list[str]) -> dict[str, str]:
    found: dict[str, str] = {}
    for start in range(0, len(paths), _BATCH):
        batch = paths[start : start + _BATCH]
        marks = ",".join("?" * len(batch))
        found.update({path: digest for path, digest in conn.execute(f"SELECT path, content_hash FROM documents WHERE path IN ({marks})", batch)})
    return found


def _neighbor(source: str, target: str, kind: str, direction: str) -> dict:
    tested = is_test_path(source) and not is_test_path(target)
    return {"path": target if direction == OUT else source, "kind": TESTS if tested else kind, "direction": direction}


def _incoming(conn: sqlite3.Connection, path: str) -> dict[str, str]:
    keys = [row[0] for row in conn.execute("SELECT DISTINCT key FROM provides WHERE path = ?", (path,))]
    if not keys:
        return {}
    marks = ",".join("?" * len(keys))
    candidates = [row[0] for row in conn.execute(
        f"SELECT DISTINCT source FROM edges WHERE target IN ({marks}) AND source <> ? ORDER BY source LIMIT ?",
        (*keys, path, MAX_INCOMING),
    )]
    # A chave bater não basta: o namespace precisa estar à vista, o módulo Python precisa ser este e não um homônimo.
    return {source: targets[path] for source, targets in _outgoing(conn, candidates).items() if path in targets}


def _outgoing(conn: sqlite3.Connection, sources: list[str]) -> dict[str, dict[str, str]]:
    resolved: dict[str, dict[str, str]] = {}
    for start in range(0, len(sources), _BATCH):
        batch = sources[start : start + _BATCH]
        marks = ",".join("?" * len(batch))
        scopes: dict[str, set[str]] = {}
        for path, namespace in conn.execute(f"SELECT path, namespace FROM scopes WHERE path IN ({marks})", batch):
            scopes.setdefault(path, set()).add(namespace)
        providers: dict[tuple[str, str, str], list[tuple[str, str]]] = {}
        for source, kind, target, path, scope in conn.execute(
            f"""
            SELECT e.source, e.kind, e.target, p.path, p.scope
            FROM edges e JOIN provides p ON p.key = e.target
            WHERE e.source IN ({marks})
            """,
            batch,
        ):
            if path != source:
                providers.setdefault((source, kind, target), []).append((path, scope))

        by_name: list[tuple[str, list[str]]] = []
        for (source, kind, target), found in providers.items():
            if kind == TESTS:
                by_name.append((source, [path for path, _ in found]))
                continue
            for path in _choose(source, target, found, scopes.get(source, set())):
                resolved.setdefault(source, {}).setdefault(path, kind)
        for source, candidates in by_name:
            targets = resolved.get(source, {})
            # O nome sozinho não prova nada (test_references.py não testa references.py): vale quando o teste também importa
            # ou usa o arquivo. A convenção só diz qual das dependências do teste é o arquivo testado.
            for path in candidates:
                if path in targets:
                    targets[path] = TESTS
    for targets in resolved.values():
        _drop_redundant_packages(targets)
    return resolved


def _drop_redundant_packages(targets: dict[str, str]) -> None:
    """``from pacote import modulo`` procura o pacote e o módulo; achado o módulo, o ``__init__.py`` do pacote só repete."""
    for path in [path for path in targets if path.endswith("/__init__.py")]:
        folder = path[: -len("__init__.py")]
        if any(other != path and other.startswith(folder) for other in targets):
            del targets[path]


def _choose(source: str, target: str, found: list[tuple[str, str]], scopes: set[str]) -> list[str]:
    if target.startswith("cs:"):
        return [path for path, scope in found if scope in scopes]
    if target.startswith("py:"):
        return _python(source, target[3:], [path for path, _ in found])
    return [path for path, _ in found]


def _python(source: str, module: str, candidates: list[str]) -> list[str]:
    """
    A raiz dos imports não está escrita em lugar nenhum: o arquivo ``a/b/c.py`` responde por ``c``, ``b.c`` e ``a.b.c``. Vale
    o candidato cuja raiz é uma pasta acima de quem importa, e entre eles o de raiz mais próxima. Um módulo com pacote
    (``pacote.modulo``) e um único candidato no projeto também vale: é o caso da pasta de testes ao lado de ``src``.
    """
    size = module.count(".") + 1
    best: list[str] = []
    depth = -1
    for path in candidates:
        parts = path.rsplit(".", 1)[0].split("/")
        if parts[-1] == "__init__":
            parts = parts[:-1]
        root = "/".join(parts[:-size])
        if root and not source.startswith(root + "/"):
            continue
        level = len(parts) - size
        if level > depth:
            best, depth = [path], level
        elif level == depth:
            best.append(path)
    if best:
        return best
    return candidates if size > 1 and len(candidates) == 1 else []


__all__ = ["IMPORTS", "IN", "OUT", "TESTS", "USES", "dependents", "depends", "neighbors", "pairs", "related", "stats", "summary"]
