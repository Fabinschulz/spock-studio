"""Como dois arquivos se ligam: o menor caminho de dependência entre eles e os caminhos curtos (até ``slack`` saltos a mais), em cada sentido pedido.

``out`` é o caminho em que ``source`` depende de ``target``; ``in`` é o contrário; ``both`` procura os dois. A busca reaproveita a travessia do impacto
(``traversal.walk``): ela sai da ponta que depende, lendo o índice por demanda, até alcançar a outra e, sobre as arestas que essa leitura trouxe, mede a distância
de cada arquivo até o destino. Só então os caminhos são listados, por tamanho e sem repetir arquivo. Uma chave ambígua só vale como último elo, como na travessia:
o que depende de uma dúvida não é afirmado. Nenhum campo é probabilidade.

Lista vazia é "nenhum caminho conhecido", e vem com os pontos cegos: o mapa não vê o que não está no índice, o que passou da profundidade nem o que um teto cortou.
"""

from __future__ import annotations

from collections.abc import Callable, Iterator, Sequence
from dataclasses import dataclass
from datetime import UTC, datetime

from contracts.messages import REACH_MAX_PER_DEPTH, REACH_MAX_TOTAL, BetweenOptions
from knowledge import graph
from knowledge.analysis import blind_spots, freshness, strength, traversal
from knowledge.analysis import slice as graph_slice
from knowledge.analysis.records import Edge, FileFacts

KIND = "between"
IN, OUT, BOTH = "in", "out", "both"

# Quantos caminhos são montados e quantos passos a listagem dá antes de desistir: num grafo denso os caminhos de um salto a mais se multiplicam.
MAX_ENUMERATED = 200
MAX_STEPS = 50_000

LIMITATIONS = (
    "O caminho segue dependência entre arquivos (importação, uso do nome e teste): dois arquivos que só dependem de um terceiro em comum, ou que se falam por rede, fila, banco ou configuração, saem sem caminho.",
    "A força (strong, probable, possible) vem da menor classe de confiança do caminho; não é probabilidade.",
    "Uma chave ambígua só vale como último elo de um caminho: o que viria depois dela não é afirmado.",
)


@dataclass
class _Search:
    """O que a busca de um sentido achou: os caminhos, os arquivos que leu, os que o teto da travessia deixou de fora e se a listagem parou antes do fim."""

    paths: list[tuple[tuple[str, ...], tuple[Edge, ...]]]
    walked: tuple[str, ...]
    omitted: int
    stopped: bool
    doubtful: int


def between(index_root: str, project_id: str, source: str, target: str, options: BetweenOptions, root: str = "") -> dict:
    """Os caminhos curtos entre ``source`` e ``target``. Com ``root`` cada relação é conferida com o arquivo de hoje e as que mudaram saem em ``stale.files``."""
    with graph_slice.open_slice(index_root, project_id) as found:
        if found is None:
            missing = tuple(FileFacts(path, graph.NOT_INDEXED) for path in (source, target))
            spots = blind_spots.from_graph(blind_spots.Observed(seeds=missing, outbound=True))
            return _answer(_shape(None, missing, [], spots, False, 0, 0), options, (), bool(root))
        shape = found.results.cached(KIND, _question(source, target, options), lambda: _measure(found, source, target, options))
        stale = freshness.stale_files(root, shape["spans"]) if root else ()
        return _answer(shape, options, stale, bool(root))


def _question(source: str, target: str, options: BetweenOptions) -> dict:
    return {
        "source": source, "target": target, "direction": options.direction, "maxDepth": options.max_depth, "slack": options.slack,
        "maxPaths": options.max_paths, "kinds": sorted(options.kinds), "minConfidence": options.min_confidence,
    }


def _measure(found: graph_slice.Slice, source: str, target: str, options: BetweenOptions) -> dict:
    ends = found.facts([source, target])
    seeds = (ends[source], ends[target])
    results: list[tuple[str, _Search]] = []
    if all(item.state != graph.NOT_INDEXED for item in seeds):
        if options.direction != IN:
            results.append((OUT, _search(found.outgoing, source, target, options)))
        if options.direction != OUT:
            results.append((IN, _search(found.outgoing, target, source, options)))
    paths = sorted(
        ((direction, files, edges) for direction, search in results for files, edges in search.paths),
        key=lambda item: (len(item[2]), strength.order(_strength(item[2])), item[0] == IN, item[1]),
    )
    shown = paths[: options.max_paths]
    omitted = sum(search.omitted for _, search in results)
    stopped = any(search.stopped for _, search in results)
    walked = found.facts([path for _, search in results for path in search.walked])
    listed = found.facts([path for _, files, _ in shown for path in files])
    dropped_files, dropped_edges = found.dropped()
    observed = blind_spots.Observed(
        seeds=seeds, reached=tuple(listed.values()), languages=tuple(sorted({facts.language for facts in walked.values() if facts.language})),
        unmapped=tuple(sorted(found.unmapped_languages().items(), key=lambda item: (-item[1], item[0]))), dropped_files=dropped_files,
        dropped_edges=dropped_edges, ambiguous=sum(search.doubtful for _, search in results), outbound=True,
    )
    spots = list(blind_spots.from_graph(observed))
    if not paths:
        spots.append(blind_spots.BlindSpot(blind_spots.NO_KNOWN_PATH, f"Nenhum caminho de até {options.max_depth} salto(s) foi achado nos sentidos pedidos. Isso não prova que os dois não se ligam."))
    if omitted:
        spots.append(blind_spots.BlindSpot(blind_spots.SEARCH_CUT, f"A busca parou no teto de arquivos e deixou {omitted} sem abrir: pode haver caminho não visto."))
    return _shape(found.revision, seeds, shown, tuple(spots), stopped, len(paths) - len(shown), omitted)


def _search(neighbors: Callable[[str], Sequence[Edge]], start: str, end: str, options: BetweenOptions) -> _Search:
    floor = options.min_confidence or None
    read: dict[str, list[Edge]] = {}

    def recorded(file: str) -> Sequence[Edge]:
        edges = neighbors(file)
        read[file] = [edge for edge in edges if traversal.usable(edge, options.kinds, floor)]
        return edges

    walked = traversal.walk(
        [start], recorded, far=traversal.target_of, until=end, slack=options.slack, depth=options.max_depth, kinds=options.kinds, floor=floor,
        max_per_depth=REACH_MAX_PER_DEPTH, max_total=REACH_MAX_TOTAL,
    )
    into: dict[str, list[Edge]] = {}
    for edges in read.values():
        for edge in edges:
            if edge.confidence != strength.AMBIGUOUS or edge.target == end:
                into.setdefault(edge.target, []).append(edge)
    back = traversal.walk(
        [end], lambda file: into.get(file, ()), depth=options.max_depth, kinds=options.kinds, max_per_depth=REACH_MAX_TOTAL, max_total=REACH_MAX_TOTAL,
        past_doubt=True,
    )
    distance = {item.file: item.distance for item in back.reached}
    paths: list[tuple[tuple[str, ...], tuple[Edge, ...]]] = []
    stopped = False
    if start in distance:
        budget = [MAX_STEPS]
        for length in range(distance[start], min(distance[start] + options.slack, options.max_depth) + 1):
            for item in _of_length(start, end, length, read, distance, budget):
                if len(paths) == MAX_ENUMERATED:
                    stopped = True
                    break
                paths.append(item)
            if stopped:
                break
        stopped = stopped or budget[0] <= 0
    return _Search(paths, (start, *(item.file for item in walked.reached)), walked.cut.omitted, stopped, sum(1 for item in walked.reached if item.strength == strength.POSSIBLE))


def _of_length(
    start: str, end: str, length: int, forward: dict[str, list[Edge]], distance: dict[str, int], budget: list[int],
) -> Iterator[tuple[tuple[str, ...], tuple[Edge, ...]]]:
    """Os caminhos simples de ``start`` a ``end`` com exatamente ``length`` elos, em ordem de arquivo; ``distance`` poda o que já não chega."""
    files = [start]
    hops: list[Edge] = []

    def visit(node: str, left: int) -> Iterator[tuple[tuple[str, ...], tuple[Edge, ...]]]:
        for edge in sorted(forward.get(node, ()), key=lambda item: item.target):
            following = edge.target
            if budget[0] <= 0 or following in files:
                continue
            budget[0] -= 1
            if following == end:
                if left == 1:
                    yield (*files, end), (*hops, edge)
                continue
            if edge.confidence == strength.AMBIGUOUS or distance.get(following, left) > left - 1:
                continue
            files.append(following)
            hops.append(edge)
            yield from visit(following, left - 1)
            files.pop()
            hops.pop()

    yield from visit(start, length)


def _confidence(edges: Sequence[Edge]) -> str:
    found: str | None = None
    for edge in edges:
        found = strength.weakest(found, edge.confidence)
    return found or strength.INFERRED


def _strength(edges: Sequence[Edge]) -> str:
    return strength.classify(_confidence(edges))


def _shape(
    revision: int | None, seeds: tuple[FileFacts, ...], shown: list, spots: Sequence[blind_spots.BlindSpot], stopped: bool, paths_omitted: int, walk_omitted: int,
) -> dict:
    return {
        "graphRevision": revision,
        "source": {"file": seeds[0].path, "state": seeds[0].state},
        "target": {"file": seeds[1].path, "state": seeds[1].state},
        "shortest": min((len(edges) for _, _, edges in shown), default=None),
        "paths": [_path(direction, files, edges) for direction, files, edges in shown],
        "cut": {"paths": paths_omitted, "stopped": stopped, "walk": walk_omitted},
        "blindSpots": [{"kind": spot.kind, "detail": spot.detail, "where": spot.where} for spot in spots],
        "spans": freshness.spans_of(edge for _, _, edges in shown for edge in edges),
    }


def _path(direction: str, files: tuple[str, ...], edges: tuple[Edge, ...]) -> dict:
    return {
        "direction": direction, "length": len(edges), "strength": _strength(edges), "pathConfidence": _confidence(edges), "files": list(files),
        "links": [_link(edge) for edge in edges],
    }


def _link(edge: Edge) -> dict:
    found = {
        "source": edge.source, "target": edge.target, "kind": edge.kind, "confidence": edge.confidence,
        "evidence": None if edge.evidence is None else {"file": edge.evidence.file, "startLine": edge.evidence.start_line, "endLine": edge.evidence.end_line},
    }
    if edge.confidence == strength.AMBIGUOUS:
        found["candidates"] = list(edge.candidates)
        found["candidatesTotal"] = edge.candidates_total
    return found


def _answer(shape: dict, options: BetweenOptions, stale: tuple[str, ...], disk_checked: bool) -> dict:
    limits = (f"São os caminhos mais curtos e os até {options.slack} salto(s) mais longos, até {options.max_depth} saltos; caminho maior não é procurado.", *LIMITATIONS)
    return {
        "graphRevision": shape["graphRevision"],
        "generatedAt": datetime.now(UTC).isoformat(timespec="seconds").replace("+00:00", "Z"),
        "source": shape["source"],
        "target": shape["target"],
        "direction": options.direction,
        "maxDepth": options.max_depth,
        "shortest": shape["shortest"],
        "paths": shape["paths"],
        "cut": shape["cut"],
        "blindSpots": [
            *shape["blindSpots"],
            *({"kind": spot.kind, "detail": spot.detail, "where": spot.where} for spot in blind_spots.from_disk(stale, disk_checked)),
        ],
        "stale": {"checked": disk_checked, "files": list(stale)},
        "limitations": list(limits),
    }
