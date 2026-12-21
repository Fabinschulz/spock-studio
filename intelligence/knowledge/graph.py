"""A consulta do mapa estrutural: liga o que um arquivo procura (``graph_edges``) a quem oferece (``provides``).

A ligação é feita aqui, e não na indexação, porque depende dos outros arquivos: um arquivo novo pode passar a responder por
uma chave que outro já procurava, sem que esse outro seja reindexado. Uma relação só sai quando a regra da linguagem a
prova; na dúvida (dois arquivos respondem pela mesma chave e nada desempata), não sai.

A leitura é direto de ``graph_edges``. Cada relação
ligada sabe a classe de confiança da aresta que a produziu e, quando a chave levou a mais de um arquivo, diz ``ambiguous`` e quais
eram os candidatos: ``resolved`` nunca sai daqui, porque ligar por texto não é resolver por análise semântica.
"""

from __future__ import annotations

import re
import sqlite3
from pathlib import Path
from typing import Callable, NamedTuple

from knowledge import csproject, graph_rows, index, store, tsalias
from knowledge.chunking import is_test_path
from knowledge.structure import (
    ALIAS_PREFIX,
    EXTENSION_PREFIX,
    IMPORTS,
    MAPPED_LANGUAGES,
    QUALIFIED_PREFIX,
    TESTS,
    UNMAPPED_EXTENSIONS,
    USES,
)

OUT = "out"
IN = "in"
_BATCH = 300
# Um tipo usado pelo projeto inteiro tem milhares de dependentes; quem pergunta por vizinhos quer os primeiros, não todos.
MAX_INCOMING = 200
AMBIGUOUS = "ambiguous"
# Uma chave que leva a muitos arquivos mostra os primeiros candidatos e a contagem total.
MAX_CANDIDATES = 5
# O teto do que ``stale`` lê do disco por arquivo: um arquivo maior que o que o índice aceita nunca teve o trecho gravado inteiro.
MAX_STALE_BYTES = 2_000_000


class Note(NamedTuple):
    """O que a ligação sabe da aresta que a produziu: a classe gravada (ou ``ambiguous``), os candidatos e a chave bruta."""

    confidence: str
    candidates: tuple[str, ...]
    kind: str
    key: str


def related(index_root: str, project_id: str, paths: list[str]) -> dict[str, dict[str, str]]:
    """Do que cada arquivo depende: ``{arquivo: {dependência: tipo da relação}}``. Arquivo sem relação provada não aparece."""
    wanted = list(dict.fromkeys(paths))
    file = store.index_file(index_root, project_id)
    if not wanted or not file.exists():
        return {}
    with store.session(file) as conn:
        return _outgoing(conn, wanted)


def cuts(index_root: str, project_id: str, paths: list[str]) -> dict[str, int]:
    """
    Os arquivos cujas arestas o extrator cortou (``MAX_EDGES``) e quantas arestas distintas ele tirou: ``related`` mostra só as que
    ficaram, e um arquivo ausente aqui não perdeu nenhuma. Arquivo fora do índice não aparece.
    """
    wanted = list(dict.fromkeys(paths))
    file = store.index_file(index_root, project_id)
    if not wanted or not file.exists():
        return {}
    found: dict[str, int] = {}
    with store.session(file) as conn:
        for start in range(0, len(wanted), _BATCH):
            batch = wanted[start : start + _BATCH]
            marks = ",".join("?" * len(batch))
            found.update(dict(conn.execute(f"SELECT path, edges_dropped FROM documents WHERE edges_dropped > 0 AND path IN ({marks})", batch)))
    return found


def neighbors(index_root: str, project_id: str, path: str, limit: int = 50, root: str | None = None) -> list[dict]:
    """
    Os vizinhos de um salto: de quem o arquivo depende (``out``) e quem depende dele (``in``). Um teste que depende de um
    arquivo de produção sai como ``tests``. Cada vizinho traz a classe de confiança da aresta (``confidence``) e, quando a chave levou a
    mais de um arquivo, ``ambiguous`` com os ``candidates`` (os primeiros) e ``candidatesTotal``.

    Com ``root`` (a pasta do projeto), as arestas que têm evidência ganham ``stale``: verdadeiro quando o trecho gravado já não é o do
    arquivo de hoje. Só os vizinhos que a resposta devolve são conferidos, e cada arquivo de origem é lido uma vez: no máximo ``limit``
    leituras de disco mais a do próprio arquivo. Sem ``root`` nada é lido do disco e nenhum vizinho traz ``stale``.
    """
    file = store.index_file(index_root, project_id)
    if not file.exists():
        return []
    with store.session(file) as conn:
        out_notes: dict[str, dict[str, Note]] = {}
        in_notes: dict[str, dict[str, Note]] = {}
        outgoing = _outgoing(conn, [path], out_notes).get(path, {})
        incoming = _incoming(conn, path, in_notes)
        found = [_neighbor(path, target, kind, OUT, out_notes.get(path, {}).get(target)) for target, kind in outgoing.items()]
        found += [_neighbor(source, path, kind, IN, in_notes.get(source, {}).get(path)) for source, kind in incoming.items()]
        found.sort(key=lambda item: (item["direction"] != OUT, item["kind"], item["path"]))
        found = found[:limit]
        if root:
            _mark_stale(conn, Path(root).resolve(), path, found, out_notes.get(path, {}), in_notes)
    return found


def dependents(index_root: str, project_id: str, path: str, kind: str | None = None) -> list[str]:
    """Quem depende do arquivo; com ``kind='tests'``, só os testes dele."""
    return [item["path"] for item in neighbors(index_root, project_id, path, MAX_INCOMING)
            if item["direction"] == IN and (kind is None or item["kind"] == kind)]


MAX_DEFINITIONS = 20


def definitions(index_root: str, project_id: str, names: list[str], limit: int = MAX_DEFINITIONS) -> list[dict]:
    """
    Onde cada nome é declarado: o arquivo e a linha do trecho que o declara. Vale o nome inteiro ou o último segmento de um nome
    qualificado (``Charge`` em ``X.Charge``), sem distinguir maiúsculas, como a busca por símbolo. Documentos do motor (``@...``)
    não declaram nada; o código de produção vem antes do teste.
    """
    wanted = [name.lower() for name in dict.fromkeys(names) if name]
    file = store.index_file(index_root, project_id)
    if not wanted or not file.exists():
        return []
    marks = ",".join("?" * len(wanted))
    with store.session(file) as conn:
        rows = conn.execute(
            f"""
            SELECT s.path, c.start_line, c.heading, d.indexed_at, MIN(CASE WHEN s.name IN ({marks}) THEN 0 ELSE 1 END)
            FROM symbols s JOIN chunks c ON c.chunk_id = s.chunk_id JOIN documents d ON d.path = s.path
            WHERE (s.name IN ({marks}) OR s.tail IN ({marks})) AND s.path NOT LIKE '@%'
            GROUP BY s.path, c.start_line, c.heading, d.indexed_at
            """,
            (*wanted, *wanted, *wanted),
        ).fetchall()
    ordered = sorted(rows, key=lambda row: (row[4], is_test_path(row[0]), row[0], row[1]))
    return [{"path": path, "line": line, "heading": heading, "indexedAt": at} for path, line, heading, at, _ in ordered[: max(1, limit)]]


def users(index_root: str, project_id: str, paths: list[str]) -> dict[str, dict]:
    """
    Quem depende de cada arquivo, com o tipo da relação, e se o índice cortou a lista (``MAX_INCOMING``): um arquivo usado pelo
    projeto inteiro mostra só os primeiros. Um teste que depende de um arquivo de produção sai como ``tests``.
    """
    wanted = list(dict.fromkeys(paths))
    file = store.index_file(index_root, project_id)
    if not wanted or not file.exists():
        return {}
    found: dict[str, dict] = {}
    with store.session(file) as conn:
        for path in wanted:
            items = [_neighbor(source, path, kind, IN) for source, kind in sorted(_incoming(conn, path).items())]
            found[path] = {"dependents": [{"path": item["path"], "kind": item["kind"]} for item in items], "cut": incoming_cut(conn, path)}
    return found


MAX_FILE_NEIGHBORS = 20
READ, UNMAPPED, NO_EXTRACTOR, NOT_INDEXED, NOT_READ = "read", "unmapped", "noExtractor", "notIndexed", "notRead"


def of_files(index_root: str, project_id: str, paths: list[str], limit: int = MAX_FILE_NEIGHBORS,
             stop: Callable[[], bool] | None = None) -> list[dict]:
    """
    O que o mapa registra de cada arquivo, na ordem pedida e com o estado que explica o que a lista vazia quer dizer. ``read`` com
    listas vazias é "nenhuma relação registrada": o mapa só registra o que consegue provar. Os dois lados saem com testes primeiro,
    depois por tipo e caminho, até ``limit``; ``total`` é a contagem que o índice trouxe e ``cut`` diz que o índice cortou os
    dependentes antes disso (``MAX_INCOMING``). Quando ``stop`` responde verdadeiro os arquivos que faltam saem ``notRead``.
    """
    wanted = list(dict.fromkeys(paths))
    file = store.index_file(index_root, project_id)
    if not file.exists():
        return [_file_entry(path, NOT_INDEXED, None) for path in wanted]
    entries: list[dict] = []
    with store.session(file) as conn:
        for path in wanted:
            if stop is not None and stop():
                entries.append(_file_entry(path, NOT_READ, None))
                continue
            row = conn.execute("SELECT language, indexed_at FROM documents WHERE path = ?", (path,)).fetchone()
            if row is None:
                entries.append(_file_entry(path, NOT_INDEXED, None))
            elif unmapped_name(path, row[0]):
                entries.append(_file_entry(path, UNMAPPED, row[1]))
            elif row[0] not in MAPPED_LANGUAGES:
                entries.append(_file_entry(path, NO_EXTRACTOR, row[1]))
            else:
                incoming = [_neighbor(source, path, kind, IN) for source, kind in _incoming(conn, path).items()]
                outgoing = [_neighbor(path, target, kind, OUT) for target, kind in _outgoing(conn, [path]).get(path, {}).items()]
                entries.append({
                    **_file_entry(path, READ, row[1]),
                    "dependents": _side(incoming, limit, incoming_cut(conn, path)),
                    "dependencies": _side(outgoing, limit, None),
                })
    return entries


def not_read(paths: list[str]) -> list[dict]:
    """Quando a leitura inteira falhou: nada se sabe dos arquivos, e a lista vazia não pode passar por "sem relação"."""
    return [_file_entry(path, NOT_READ, None) for path in dict.fromkeys(paths)]


def _file_entry(path: str, state: str, indexed_at: str | None) -> dict:
    return {"file": path, "state": state, "indexedAt": indexed_at, "dependents": _side([], 0, False), "dependencies": _side([], 0, None)}


def _side(neighbors: list[dict], limit: int, cut: bool | None) -> dict:
    ordered = sorted(neighbors, key=lambda item: (item["kind"] != TESTS, item["kind"], item["path"]))
    side = {"total": len(ordered), "items": [{"file": item["path"], "kind": item["kind"]} for item in ordered[:limit]]}
    if cut is not None:
        side["cut"] = cut
    return side


def pairs(index_root: str, project_id: str, path: str) -> list[str]:
    """Os testes que levam o nome do arquivo e dependem dele: o par de um para um, não todo teste que o importa."""
    file = store.index_file(index_root, project_id)
    if not file.exists():
        return []
    with store.session(file) as conn:
        return sorted(source for source, kind in _incoming(conn, path).items() if kind == TESTS)


# Um módulo grande tem arquivos demais para ler um a um: o foco olha os primeiros e diz que cortou.
MAX_MEMBERS = 200
MAX_AROUND = 24


def around(index_root: str, project_id: str, path: str, limit: int = MAX_AROUND) -> dict:
    """
    O que liga um arquivo ou uma pasta (módulo) ao resto do projeto: quem depende dele (``in``) e do que ele depende (``out``), sempre do lado
    de fora da pasta. Cada vizinho sai uma vez, com quantos arquivos do módulo falam com ele (``via``). Só lê o índice.
    """
    file = store.index_file(index_root, project_id)
    empty = {"members": 0, "truncated": False, "relations": [], "indexedAt": None}
    if not path or not file.exists():
        return empty
    folder = path.rstrip("/") + "/"
    with store.session(file) as conn:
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
        for targets in _outgoing(conn, members).values():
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
    file = store.index_file(index_root, project_id)
    if not file.exists():
        return {"edges": 0, "provides": 0}
    with store.session(file) as conn:
        return {
            # ``weight`` conta as repetições da mesma aresta: a soma é o que ``edges`` tinha linha por linha.
            "edges": conn.execute("SELECT COALESCE(SUM(weight), 0) FROM graph_edges").fetchone()[0],
            "provides": conn.execute("SELECT COUNT(*) FROM provides").fetchone()[0],
        }


def depends(index_root: str, project_id: str, paths: list[str], limit: int = 30) -> dict[str, list[dict]]:
    """
    Do que cada arquivo depende, com o hash que o índice guarda de cada dependência. Quem compara esse hash com o arquivo de hoje
    sabe que a dependência mudou depois da indexação, sem reindexar nada: o que se escreveu sobre quem a usa pode estar velho.
    """
    wanted = list(dict.fromkeys(paths))
    file = store.index_file(index_root, project_id)
    if not wanted or not file.exists():
        return {}
    found: dict[str, list[dict]] = {}
    with store.session(file) as conn:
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
    file = store.index_file(index_root, project_id)
    empty = {
        "files": 0, "relations": {IMPORTS: 0, USES: 0, TESTS: 0}, "unmapped": [], "dependentsCut": 0, "edgesCut": 0, "edgesDropped": 0,
        "ambiguous": 0, "commits": 0, "touches": 0,
        "links": {kind: 0 for kind in index.LINK_KINDS}, "runs": 0, "reviews": 0, "releases": 0,
    }
    if not file.exists():
        return empty
    with store.session(file) as conn:
        documents = conn.execute("SELECT path, language FROM documents").fetchall()
        files = [(path, language) for path, language in documents if not path.startswith("@")]
        relations = {IMPORTS: 0, USES: 0, TESTS: 0}
        ambiguous = 0
        paths = [path for path, _ in files]
        for start in range(0, len(paths), _BATCH):
            notes: dict[str, dict[str, Note]] = {}
            for targets in _outgoing(conn, paths[start : start + _BATCH], notes, only_ambiguous=True).values():
                for kind in targets.values():
                    relations[kind] = relations.get(kind, 0) + 1
            ambiguous += sum(len(held) for held in notes.values())
        counted = dict(conn.execute(
            f"SELECT kind, SUM(weight) FROM graph_edges WHERE kind IN ({','.join('?' * (1 + len(index.LINK_KINDS)))}) GROUP BY kind",
            (index.TOUCHES, *index.LINK_KINDS),
        ))
        unmapped: dict[str, int] = {}
        for path, language in files:
            name = unmapped_name(path, language)
            if name:
                unmapped[name] = unmapped.get(name, 0) + 1
        return {
            "files": len(files),
            "relations": relations,
            "unmapped": [{"language": name, "files": count} for name, count in sorted(unmapped.items(), key=lambda item: (-item[1], item[0]))],
            "dependentsCut": _cut(conn),
            # Os arquivos cujas arestas o extrator cortou, e quantas arestas foram (``cuts``).
            "edgesCut": conn.execute("SELECT COUNT(*) FROM documents WHERE edges_dropped > 0 AND path NOT LIKE '@%'").fetchone()[0],
            "edgesDropped": conn.execute("SELECT COALESCE(SUM(edges_dropped), 0) FROM documents WHERE path NOT LIKE '@%'").fetchone()[0],
            # As relações entre arquivos cuja chave levou a mais de um candidato: contadas como relação, e nenhuma delas é afirmada.
            "ambiguous": ambiguous,
            "commits": sum(1 for path, _ in documents if path.startswith(index.ACTIVITY_PREFIX)),
            "touches": counted.get(index.TOUCHES, 0),
            # As arestas que os documentos do motor trazem (violação, pull request, execução ou revisão, versão) e quantos há de cada um.
            "links": {kind: counted.get(kind, 0) for kind in index.LINK_KINDS},
            "runs": sum(1 for path, _ in documents if path.startswith("@run/")),
            "reviews": sum(1 for path, _ in documents if path.startswith("@review/")),
            "releases": sum(1 for path, _ in documents if path.startswith("@release/")),
        }


def snapshot(index_root: str, project_id: str, module: str | None = None) -> dict:
    """
    O mapa inteiro para a tela, em dois níveis. Sem ``module``: os módulos (a pasta de primeiro nível, como o índice os guarda) e o
    que liga um ao outro. Com ``module``: os arquivos dele e as relações deles, dentro do módulo e para fora. Só lê o índice e liga
    pelas mesmas regras de ``neighbors``: nenhuma relação nova sai daqui.
    """
    file = store.index_file(index_root, project_id)
    if not file.exists():
        return _empty_overview() if module is None else _empty_detail(module)
    with store.session(file) as conn:
        return _overview(conn) if module is None else _detail(conn, module)


# A série traz os módulos de mais commits; o resto só entra na contagem do que foi cortado.
MAX_SERIES_MODULES = 40
_COMMIT_MONTH = re.compile(r"^Data: (\d{4}-\d{2})-\d{2}", re.MULTILINE)


def series(index_root: str, project_id: str) -> dict:
    """
    Quantos commits do histórico indexado há em cada mês, no projeto e em cada módulo. Só contagem: nenhum sha, mensagem, autor ou
    caminho de arquivo sai daqui. Um commit que toca dois módulos conta nos dois; o total do projeto conta cada commit uma vez. O
    módulo é o que o arquivo tem hoje no índice: arquivo apagado ou renomeado depois já não conta no módulo, e o commit segue no
    projeto. ``documents`` é quantos commits o índice tem (com ou sem data), para quem chama saber se chegou ao teto.
    """
    file = store.index_file(index_root, project_id)
    if not file.exists():
        return _empty_series()
    with store.session(file) as conn:
        months: dict[str, str] = {}
        documents = 0
        for path, body in conn.execute(
            "SELECT d.path, c.body FROM documents d LEFT JOIN chunks c ON c.path = d.path WHERE substr(d.path, 1, ?) = ? ORDER BY d.path, c.start_line",
            (len(index.ACTIVITY_PREFIX), index.ACTIVITY_PREFIX),
        ):
            if path not in months:
                months[path] = ""
                documents += 1
            if not months[path] and body and (found := _COMMIT_MONTH.search(body)):
                months[path] = found.group(1)
        by_module: dict[str, dict[str, int]] = {}
        seen: set[tuple[str, str]] = set()
        for source, module in conn.execute(
            "SELECT DISTINCT e.owner_file, d.module FROM graph_edges e INDEXED BY ge_key JOIN documents d ON d.path = e.target_key "
            "WHERE e.kind = ? AND substr(e.owner_file, 1, ?) = ?",
            (index.TOUCHES, len(index.ACTIVITY_PREFIX), index.ACTIVITY_PREFIX),
        ):
            month = months.get(source)
            if month and (source, module) not in seen:
                seen.add((source, module))
                counts = by_module.setdefault(_module_id(module), {})
                counts[month] = counts.get(month, 0) + 1
    dated = [month for month in months.values() if month]
    project: dict[str, int] = {}
    for month in dated:
        project[month] = project.get(month, 0) + 1
    ranked = sorted(((sum(counts.values()), name, counts) for name, counts in by_module.items()), key=lambda item: (-item[0], item[1]))
    return {
        "from": min(dated) if dated else None,
        "to": max(dated) if dated else None,
        "commits": len(dated),
        "undated": documents - len(dated),
        "documents": documents,
        "project": _months(project),
        "modules": [{"id": name, "total": total, "months": _months(counts)} for total, name, counts in ranked[:MAX_SERIES_MODULES]],
        "modulesCut": max(0, len(ranked) - MAX_SERIES_MODULES),
    }


def _months(counts: dict[str, int]) -> list[dict]:
    return [{"month": month, "commits": counts[month]} for month in sorted(counts)]


def _empty_series() -> dict:
    return {"from": None, "to": None, "commits": 0, "undated": 0, "documents": 0, "project": [], "modules": [], "modulesCut": 0}


# Um módulo com milhares de arquivos não cabe numa cena: a tela recebe os de maior grau e a contagem do total.
MAX_SNAPSHOT_FILES = 300
# Quantos arquivos de um módulo entram na conta de grau; o resto só entra na contagem.
MAX_CONSIDERED = 2000
MAX_SNAPSHOT_LINKS = 2000
# Os arquivos da raiz do projeto não têm pasta; a tela precisa de um nome para pedi-los.
ROOT_MODULE = "."
_EVIDENCE = {index.TOUCHES: "commits", "violates": "violations", "anchors": "anchored", "changes": "pullRequests"}


def _empty_overview() -> dict:
    return {"module": None, "modules": [], "links": [], "linksCut": 0}


def _empty_detail(module: str) -> dict:
    return {"module": module, "members": 0, "truncated": False, "files": [], "links": [], "external": []}


def _module_id(module: str) -> str:
    return module or ROOT_MODULE


def unmapped_name(path: str, language: str) -> str | None:
    return UNMAPPED_EXTENSIONS.get(path.rsplit(".", 1)[-1].lower()) if language == "text" and "." in path else None


def _evidence(conn: sqlite3.Connection, key: str, where: str = "", params: tuple = ()) -> dict[str, dict[str, int]]:
    """Quantos commits, violações, execuções ou revisões e pull requests apontam para cada arquivo (``key`` = ``e.target``) ou módulo."""
    found: dict[str, dict[str, int]] = {}
    marks = ",".join("?" * len(_EVIDENCE))
    rows = conn.execute(
        f"SELECT {key}, e.kind, COUNT(DISTINCT e.owner_file) FROM graph_edges e JOIN documents d ON d.path = e.target_key "
        f"WHERE e.kind IN ({marks}) {where} GROUP BY {key}, e.kind",
        (*_EVIDENCE, *params),
    )
    for name, kind, count in rows:
        found.setdefault(name, {})[_EVIDENCE[kind]] = count
    return found


def _evidence_fields(found: dict[str, int] | None) -> dict[str, int]:
    return {name: (found or {}).get(name, 0) for name in _EVIDENCE.values()}


def _overview(conn: sqlite3.Connection) -> dict:
    rows = conn.execute("SELECT path, language, module, indexed_at, edges_dropped FROM documents WHERE path NOT LIKE '@%'").fetchall()
    module_of = {path: _module_id(module) for path, _, module, _, _ in rows}
    modules: dict[str, dict] = {}
    for path, language, module, at, dropped in rows:
        entry = modules.setdefault(
            _module_id(module), {"id": _module_id(module), "files": 0, "unmapped": 0, "internal": 0, "edgesCut": 0, "indexedAt": at}
        )
        entry["files"] += 1
        entry["edgesCut"] += dropped > 0
        entry["unmapped"] += unmapped_name(path, language) is not None
        entry["indexedAt"] = max(entry["indexedAt"], at)
    counts: dict[tuple[str, str, str], int] = {}
    doubtful: dict[tuple[str, str, str], int] = {}
    paths = list(module_of)
    for start in range(0, len(paths), _BATCH):
        notes: dict[str, dict[str, Note]] = {}
        for source, targets in _outgoing(conn, paths[start : start + _BATCH], notes, only_ambiguous=True).items():
            held = notes.get(source, {})
            for target, kind in targets.items():
                if target not in module_of:
                    continue
                origin, destination = module_of[source], module_of[target]
                if origin == destination:
                    modules[origin]["internal"] += 1
                else:
                    key = (origin, destination, kind)
                    counts[key] = counts.get(key, 0) + 1
                    if target in held:
                        doubtful[key] = doubtful.get(key, 0) + 1
    evidence = _evidence(conn, "d.module")
    for entry in modules.values():
        module = "" if entry["id"] == ROOT_MODULE else entry["id"]
        entry.update(_evidence_fields(evidence.get(module)))
    ordered = sorted(counts.items(), key=lambda item: (-item[1], item[0]))
    return {
        "module": None,
        "modules": sorted(modules.values(), key=lambda entry: (-entry["files"], entry["id"])),
        "links": [
            {"source": s, "target": t, "kind": kind, "count": count, "ambiguous": doubtful.get((s, t, kind), 0)}
            for (s, t, kind), count in ordered[:MAX_SNAPSHOT_LINKS]
        ],
        "linksCut": max(0, len(ordered) - MAX_SNAPSHOT_LINKS),
    }


def _detail(conn: sqlite3.Connection, module: str) -> dict:
    stored = "" if module == ROOT_MODULE else module
    rows = conn.execute(
        "SELECT path, language, indexed_at, edges_dropped FROM documents WHERE module = ? AND path NOT LIKE '@%' ORDER BY path", (stored,)
    ).fetchall()
    if not rows:
        return _empty_detail(module)
    considered = [row[0] for row in rows[:MAX_CONSIDERED]]
    outgoing: dict[str, dict[str, str]] = {}
    notes: dict[str, dict[str, Note]] = {}
    for start in range(0, len(considered), _BATCH):
        outgoing.update(_outgoing(conn, considered[start : start + _BATCH], notes))
    inside = set(considered)
    degree = {path: 0 for path in considered}
    for source, targets in outgoing.items():
        for target in targets:
            degree[source] += 1
            if target in inside:
                degree[target] += 1
    shown = sorted(considered, key=lambda path: (-degree[path], path))[:MAX_SNAPSHOT_FILES]
    kept = set(shown)
    links = [
        {"source": source, "target": target, "kind": kind, **_confidence_fields(notes[source][target])}
        for source in shown for target, kind in sorted(outgoing.get(source, {}).items()) if target in kept
    ]
    leaving: dict[tuple[str, str, str, str], int] = {}
    outside = sorted({target for source in shown for target in outgoing.get(source, {}) if target not in inside})
    outside_module = {path: _module_id(m) for path, m in _modules_of(conn, outside).items()}
    for source in shown:
        for target, kind in outgoing.get(source, {}).items():
            if target not in inside and target in outside_module:
                key = (source, outside_module[target], kind, OUT)
                leaving[key] = leaving.get(key, 0) + 1
    arriving = {member: {source: kind for source, kind in _incoming(conn, member).items() if source not in inside} for member in shown}
    origin_module = _modules_of(conn, sorted({source for found in arriving.values() for source in found}))
    for member, found in arriving.items():
        for source, kind in found.items():
            degree[member] += 1
            key = (member, _module_id(origin_module.get(source, "")), TESTS if is_test_path(source) and not is_test_path(member) else kind, IN)
            leaving[key] = leaving.get(key, 0) + 1
    marks = ",".join("?" * len(shown))
    evidence = _evidence(conn, "e.target_key", f"AND e.target_key IN ({marks})", tuple(shown))
    by_path = {path: (language, at) for path, language, at, _ in rows}
    dropped = {path: count for path, _, _, count in rows}
    files = [
        {
            "path": path, "language": by_path[path][0], "indexedAt": by_path[path][1], "degree": degree[path],
            "test": is_test_path(path), "unmapped": unmapped_name(path, by_path[path][0]) is not None, "edgesDropped": dropped[path],
            **_evidence_fields(evidence.get(path)),
        }
        for path in sorted(shown, key=lambda path: (-degree[path], path))
    ]
    external = [
        {"file": file, "module": other, "kind": kind, "direction": direction, "count": count}
        for (file, other, kind, direction), count in sorted(leaving.items())
    ]
    return {"module": module, "members": len(rows), "truncated": len(rows) > len(shown), "files": files, "links": links, "external": external}


def _modules_of(conn: sqlite3.Connection, paths: list[str]) -> dict[str, str]:
    found: dict[str, str] = {}
    for start in range(0, len(paths), _BATCH):
        batch = paths[start : start + _BATCH]
        marks = ",".join("?" * len(batch))
        found.update({path: module for path, module in conn.execute(f"SELECT path, module FROM documents WHERE path IN ({marks})", batch)})
    return found


def _cut(conn: sqlite3.Connection) -> int:
    """Quantos arquivos têm dependentes demais: ``dependents`` e ``neighbors`` mostram só os primeiros ``MAX_INCOMING``."""
    sources = {key: count for key, count in conn.execute("SELECT target_key, COUNT(DISTINCT owner_file) FROM graph_edges GROUP BY target_key")}
    cut = 0
    for path, keys in _keys_by_path(conn).items():
        # Chave a chave a conta é um teto (o mesmo dependente pode citar duas chaves): só confirma de verdade quem passa dele.
        if sum(sources.get(key, 0) for key in keys) < MAX_INCOMING:
            continue
        marks = ",".join("?" * len(keys))
        distinct = conn.execute(
            f"SELECT COUNT(DISTINCT owner_file) FROM graph_edges WHERE target_key IN ({marks}) AND owner_file <> ?", (*keys, path)
        ).fetchone()[0]
        cut += distinct >= MAX_INCOMING
    return cut


def _keys_by_path(conn: sqlite3.Connection) -> dict[str, list[str]]:
    keys: dict[str, list[str]] = {}
    for path, key in conn.execute("SELECT DISTINCT path, key FROM provides WHERE path NOT LIKE '@%'"):
        keys.setdefault(path, []).append(key)
    aliases = tsalias.Aliases.load(conn)
    for found in keys.values():
        found.extend(aliases.specifiers(found))
    return keys


def _keys_of(conn: sqlite3.Connection, path: str) -> list[str]:
    """As chaves que levam a um arquivo: as que ele oferece e os textos de alias (``ts:@/x``) que o tsconfig faria chegar a ele."""
    keys = [row[0] for row in conn.execute("SELECT DISTINCT key FROM provides WHERE path = ?", (path,))]
    if not keys:
        return []
    return keys + tsalias.Aliases.load(conn).specifiers(keys)


def _hashes(conn: sqlite3.Connection, paths: list[str]) -> dict[str, str]:
    found: dict[str, str] = {}
    for start in range(0, len(paths), _BATCH):
        batch = paths[start : start + _BATCH]
        marks = ",".join("?" * len(batch))
        found.update({path: digest for path, digest in conn.execute(f"SELECT path, content_hash FROM documents WHERE path IN ({marks})", batch)})
    return found


def seen_kind(source: str, target: str, kind: str) -> str:
    """O tipo com que quem lê vê a relação: um teste que depende de um arquivo de produção é ``tests``, qualquer que seja a aresta."""
    return TESTS if is_test_path(source) and not is_test_path(target) else kind


def _neighbor(source: str, target: str, kind: str, direction: str, note: Note | None = None) -> dict:
    item = {"path": target if direction == OUT else source, "kind": seen_kind(source, target, kind), "direction": direction}
    return {**item, **_confidence_fields(note)} if note is not None else item


def _confidence_fields(note: Note) -> dict:
    """``confidence`` sempre; ``ambiguous`` acrescenta os primeiros candidatos e o total, para quem lê saber o que ficou sem afirmar."""
    if note.confidence != AMBIGUOUS:
        return {"confidence": note.confidence}
    return {"confidence": AMBIGUOUS, "candidates": sorted(note.candidates)[:MAX_CANDIDATES], "candidatesTotal": len(note.candidates)}


def _mark_stale(conn: sqlite3.Connection, root: Path, path: str, items: list[dict], outgoing: dict[str, Note],
                incoming: dict[str, dict[str, Note]]) -> None:
    """
    Acrescenta ``stale`` aos vizinhos cuja aresta tem evidência: o hash do trecho gravado contra o do mesmo trecho no arquivo de hoje.
    O arquivo de origem de um vizinho ``out`` é o próprio ``path``; o de um ``in`` é o vizinho. Trecho igual, a aresta continua em pé
    (o arquivo mudou em outro ponto); trecho diferente, linhas que o arquivo já não tem ou arquivo que sumiu, ``stale``. Aresta sem
    evidência (``tests`` por convenção, commits, links) e arquivo que não dá para ler ficam sem o campo: não se sabe, e o ``staleVia``
    da busca, que compara o hash do arquivo inteiro, segue cobrindo a dependência.
    """
    try:
        base = root.resolve(strict=True)
    except OSError:
        return
    by_source: dict[str, list[tuple[dict, Note]]] = {}
    for item in items:
        out = item["direction"] == OUT
        note = outgoing.get(item["path"]) if out else incoming.get(item["path"], {}).get(path)
        if note is not None:
            by_source.setdefault(path if out else item["path"], []).append((item, note))
    for source, entries in by_source.items():
        lines = _disk_lines(base, source)
        if lines is None:
            continue
        for item, note in entries:
            row = conn.execute(
                "SELECT start_line, end_line, snippet_hash FROM edge_evidence WHERE edge_id = ? ORDER BY start_line LIMIT 1",
                (graph_rows.edge_id(note.kind, graph_rows.file_id(source), note.key),),
            ).fetchone()
            if row is None or row[2] is None:
                continue
            start, end, digest = row
            item["stale"] = _span_changed(lines, start, end, digest)


def _span_changed(lines: list[str] | bool, start: int, end: int, digest: str) -> bool:
    """O trecho gravado já não é o do arquivo de hoje: ``lines`` é ``False`` (o arquivo sumiu), ou o trecho saiu do arquivo, ou o hash mudou."""
    return lines is False or not 1 <= start <= end <= len(lines) or graph_rows.snippet_hash(lines, start, end) != digest


def changed_since_index(root: str, evidence: dict[str, list[tuple[int, int, str]]]) -> list[str]:
    """
    Dos arquivos de ``evidence`` (``{arquivo: [(linha inicial, linha final, hash do trecho)]}``), os que têm um trecho diferente do que o índice
    gravou, ou que sumiram: cada arquivo é lido uma vez, e um que não dá para ler (fora da pasta, grande demais, erro de disco) não entra, porque
    não se sabe. É a mesma regra do ``stale`` de ``neighbors``.
    """
    try:
        base = Path(root).resolve(strict=True)
    except OSError:
        return []
    changed = []
    for source, spans in evidence.items():
        lines = _disk_lines(base, source)
        if lines is not None and any(_span_changed(lines, start, end, digest) for start, end, digest in spans):
            changed.append(source)
    return sorted(changed)


def _disk_lines(base: Path, path: str) -> list[str] | bool | None:
    """As linhas do arquivo como a evidência as numera; ``False`` quando o arquivo não existe mais, ``None`` quando não dá para ler."""
    try:
        target = (base / path).resolve(strict=True)
        target.relative_to(base)
        if target.stat().st_size > MAX_STALE_BYTES:
            return None
        data = target.read_bytes()
    except FileNotFoundError:
        return False
    except (OSError, ValueError):
        return None
    return graph_rows.text_lines(data.decode("utf-8-sig", errors="replace"))


def incoming_cut(conn: sqlite3.Connection, path: str) -> bool:
    """Se há tantos candidatos a dependente quanto o corte de ``_incoming``: dali em diante o índice não mostra os demais."""
    keys = _keys_of(conn, path)
    if not keys:
        return False
    marks = ",".join("?" * len(keys))
    return conn.execute(
        f"SELECT COUNT(DISTINCT owner_file) FROM graph_edges WHERE target_key IN ({marks}) AND owner_file <> ?", (*keys, path)
    ).fetchone()[0] >= MAX_INCOMING


class Dependent(NamedTuple):
    """Um arquivo que depende de outro: o tipo como ``neighbors`` o mostra e a nota da aresta que o ligou (classe, candidatos, chave bruta)."""

    path: str
    kind: str
    note: Note


def incoming(conn: sqlite3.Connection, path: str) -> list[Dependent]:
    """
    Quem depende de ``path``, por caminho, com a classe de confiança de cada relação, na mesma ligação de ``users`` e ``neighbors``:
    até ``MAX_INCOMING`` candidatos (``incoming_cut`` diz se o índice cortou). Uma relação sem nota (não acontece com a ligação de hoje) sai
    ``inferred``, a afirmação mais fraca que um extrator faz.
    """
    notes: dict[str, dict[str, Note]] = {}
    found = _incoming(conn, path, notes)
    return [
        Dependent(source, seen_kind(source, path, kind), notes.get(source, {}).get(path) or Note(graph_rows.INFERRED, (), kind, ""))
        for source, kind in sorted(found.items())
    ]


class Dependency(NamedTuple):
    """De quem um arquivo depende: o destino, o tipo como ``neighbors`` o mostra e a nota da aresta que o ligou."""

    path: str
    kind: str
    note: Note


def outgoing(conn: sqlite3.Connection, sources: list[str]) -> dict[str, list[Dependency]]:
    """
    De quem cada arquivo de ``sources`` depende, na mesma ligação de ``related`` e ``neighbors``, com a classe de confiança de cada relação. Arquivo
    sem relação provada não aparece. É a leitura de muitos arquivos de uma vez: a ligação por linguagem roda em lotes, e não uma vez por arquivo.
    """
    notes: dict[str, dict[str, Note]] = {}
    found = _outgoing(conn, sources, notes)
    return {
        source: [Dependency(target, seen_kind(source, target, kind), notes.get(source, {}).get(target) or Note(graph_rows.INFERRED, (), kind, ""))
                 for target, kind in sorted(targets.items())]
        for source, targets in found.items()
    }


def _incoming(conn: sqlite3.Connection, path: str, notes: dict[str, dict[str, Note]] | None = None) -> dict[str, str]:
    keys = _keys_of(conn, path)
    if not keys:
        return {}
    marks = ",".join("?" * len(keys))
    candidates = [row[0] for row in conn.execute(
        f"SELECT DISTINCT owner_file FROM graph_edges WHERE target_key IN ({marks}) AND owner_file <> ? ORDER BY owner_file LIMIT ?",
        (*keys, path, MAX_INCOMING),
    )]
    # A chave bater não basta: o namespace precisa estar à vista, o módulo Python precisa ser este e não um homônimo.
    return {source: targets[path] for source, targets in _outgoing(conn, candidates, notes).items() if path in targets}


def _outgoing(conn: sqlite3.Connection, sources: list[str], notes: dict[str, dict[str, Note]] | None = None,
              only_ambiguous: bool = False) -> dict[str, dict[str, str]]:
    """
    ``{origem: {destino: tipo}}`` para as origens pedidas. ``notes``, quando dado, recebe ``{origem: {destino: Note}}``: a classe da
    aresta que produziu a relação, ou ``ambiguous`` quando a chave dela levou a mais de um arquivo (todos viram candidatos, nenhum é
    afirmado). Uma relação alcançada também por uma aresta de destino único fica com a classe dessa, não com a ambígua. Com
    ``only_ambiguous``, ``notes`` só recebe as ambíguas (quem só as conta não precisa de uma nota por relação).
    """
    resolved: dict[str, dict[str, str]] = {}
    full = notes is not None and not only_ambiguous
    if notes is None:
        notes = {}
    aliases: tsalias.Aliases | None = None
    globals_ = csproject.Globals.load(conn)
    for start in range(0, len(sources), _BATCH):
        batch = sources[start : start + _BATCH]
        marks = ",".join("?" * len(batch))
        scopes: dict[str, set[str]] = {}
        for path, namespace in conn.execute(f"SELECT path, namespace FROM scopes WHERE path IN ({marks})", batch):
            scopes.setdefault(path, set()).add(namespace)
        if globals_ is not None:
            for path in batch:
                if path in scopes:
                    scopes[path] |= globals_.namespaces(path)
        providers: dict[tuple[str, str, str], list[tuple[str, str]]] = {}
        stored: dict[tuple[str, str, str], str] = {}
        # A ordem fixa decide, para a relação que duas arestas alcançam, qual tipo vale (``imports`` antes de ``uses``).
        for source, kind, target, confidence, path, scope in conn.execute(
            f"""
            SELECT g.owner_file, g.kind, g.target_key, g.confidence, p.path, p.scope
            FROM graph_edges g JOIN provides p ON p.key = g.target_key
            WHERE g.owner_file IN ({marks})
            ORDER BY g.owner_file, g.kind, g.target_key
            """,
            batch,
        ):
            if path != source:
                providers.setdefault((source, kind, target), []).append((path, scope))
                stored[(source, kind, target)] = confidence

        by_name: list[tuple[str, list[str]]] = []
        dart_packages: dict[str, str] | None = None
        aliases, aliased = _aliased(conn, batch, marks, aliases)
        for source, links in aliased.items():
            for paths, confidence, key in links:
                _link(resolved, notes, full, source, paths, IMPORTS, confidence, key)
        for (source, kind, target), found in providers.items():
            if kind == TESTS:
                by_name.append((source, [path for path, _ in found]))
                continue
            if target.startswith("dart:"):
                if dart_packages is None:
                    dart_packages = _dart_packages(conn)
                chosen = _dart(target[5:], found, scopes.get(source, set()), dart_packages)
            else:
                chosen = _choose(source, target, found, scopes.get(source, set()))
            _link(resolved, notes, full, source, chosen, kind, stored[(source, kind, target)], target)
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


def _link(resolved: dict[str, dict[str, str]], notes: dict[str, dict[str, Note]], full: bool, source: str, paths: list[str], kind: str,
          confidence: str, key: str) -> None:
    """
    Grava a relação de ``source`` com cada arquivo de ``paths`` (os candidatos de uma chave). O primeiro tipo que chega a um destino fica;
    com mais de um candidato a relação sai ``ambiguous`` e carrega todos, e uma aresta de destino único que chega ao mesmo arquivo a firma.
    Sem ``full`` só as ambíguas ficam em ``notes``: quem só conta o que é ambíguo não paga uma nota por relação.
    """
    if not paths:
        return
    chosen = paths if len(paths) == 1 else list(dict.fromkeys(paths))
    doubtful = len(chosen) > 1
    targets = resolved.setdefault(source, {})
    for path in chosen:
        if path not in targets:
            targets[path] = kind
            if doubtful or full:
                notes.setdefault(source, {})[path] = Note(AMBIGUOUS if doubtful else confidence, tuple(chosen) if doubtful else (), kind, key)
        elif not doubtful:
            held = notes.get(source)
            if held is not None and path in held and held[path].confidence == AMBIGUOUS:
                if full:
                    held[path] = Note(confidence, (), kind, key)
                else:
                    del held[path]


def _aliased(conn: sqlite3.Connection, batch: list[str], marks: str, aliases: tsalias.Aliases | None
             ) -> tuple[tsalias.Aliases | None, dict[str, list[tuple[list[str], str, str]]]]:
    """
    Os imports de TypeScript e JavaScript que não são relativos (``ts:@/lib/x``, ``ts:react``), ligados pelo tsconfig mais próximo de
    quem importa. De cada import vale a primeira chave que algum arquivo do índice oferece; pacote npm sem pasta homônima nem alias
    não acha nada e some, e uma pasta homônima só vale quando o tsconfig diz que o nome é caminho (``baseUrl``). Ver ``knowledge.tsalias``.
    Cada import ligado sai como ``(arquivos, classe da aresta, chave)``.
    """
    rows = conn.execute(
        f"SELECT owner_file, target_key, confidence FROM graph_edges WHERE owner_file IN ({marks}) AND kind = ? AND target_key >= ? AND target_key < ?",
        (*batch, IMPORTS, ALIAS_PREFIX, "ts;"),
    ).fetchall()
    if not rows:
        return aliases, {}
    aliases = aliases or tsalias.Aliases.load(conn)
    wanted = [(source, aliases.candidates(source, target[len(ALIAS_PREFIX):]), target, confidence) for source, target, confidence in rows]
    keys = sorted({key for _, candidates, _, _ in wanted for key in candidates})
    providers: dict[str, list[str]] = {}
    for start in range(0, len(keys), _BATCH):
        chunk = keys[start : start + _BATCH]
        found = conn.execute(f"SELECT key, path FROM provides WHERE key IN ({','.join('?' * len(chunk))})", chunk)
        for key, path in found:
            providers.setdefault(key, []).append(path)
    linked: dict[str, list[tuple[list[str], str, str]]] = {}
    for source, candidates, target, confidence in wanted:
        for key in candidates:
            paths = [path for path in providers.get(key, ()) if path != source]
            if paths:
                linked.setdefault(source, []).append((paths, confidence, target))
                break
    return aliases, linked


def _drop_redundant_packages(targets: dict[str, str]) -> None:
    """``from pacote import modulo`` procura o pacote e o módulo; achado o módulo, o ``__init__.py`` do pacote só repete."""
    for path in [path for path in targets if path.endswith("/__init__.py")]:
        folder = path[: -len("__init__.py")]
        if any(other != path and other.startswith(folder) for other in targets):
            del targets[path]


def _choose(source: str, target: str, found: list[tuple[str, str]], scopes: set[str]) -> list[str]:
    if target.startswith("cs:"):
        return [path for path, scope in found if scope in scopes]
    if target.startswith(QUALIFIED_PREFIX):
        # O namespace vem escrito na chave, e é ele quem prova o tipo: não depende de ``using``.
        return [path for path, _ in found]
    if target.startswith(EXTENSION_PREFIX):
        # Um método de extensão só vale quando um único arquivo o declara com o namespace à vista: com dois, não há como saber qual vale.
        visible = list(dict.fromkeys(path for path, scope in found if scope in scopes))
        return visible if len(visible) == 1 else []
    if target.startswith("py:"):
        return _python(source, target[3:], [path for path, _ in found])
    return [path for path, _ in found]


def _dart_packages(conn: sqlite3.Connection) -> dict[str, str]:
    """A pasta de cada pacote Dart e o nome que o ``pubspec.yaml`` dela declara."""
    return {folder: key[len("dartpkg:"):] for key, folder in conn.execute(
        "SELECT key, scope FROM provides WHERE key >= 'dartpkg:' AND key < 'dartpkg;'"
    )}


def _dart(rest: str, found: list[tuple[str, str]], scopes: set[str], packages: dict[str, str]) -> list[str]:
    """
    ``package:nome/a/b.dart`` é o arquivo ``a/b.dart`` sob ``lib/`` do pacote chamado ``nome``. Quem importa registrou o que
    escreveu em ``scopes``; cada candidato trouxe a pasta do pacote dele, e o nome vem do ``pubspec.yaml`` dessa pasta. Pasta sem
    ``pubspec.yaml`` no índice não tem nome, e o candidato não vale: melhor sem aresta do que a de um homônimo.
    """
    return [path for path, folder in found if folder in packages and f"package:{packages[folder]}/{rest}" in scopes]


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


__all__ = [
    "IMPORTS", "IN", "OUT", "TESTS", "USES", "Dependency", "Dependent", "Note", "around", "changed_since_index", "cuts", "definitions", "dependents",
    "depends", "incoming", "incoming_cut", "neighbors", "not_read", "of_files", "outgoing", "pairs", "related", "seen_kind", "series", "snapshot",
    "stats", "summary", "unmapped_name", "users",
]
