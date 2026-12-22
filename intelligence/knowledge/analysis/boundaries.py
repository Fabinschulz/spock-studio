"""As fronteiras do projeto: o grafo de módulos (ou o de pastas dentro de um módulo) com a confiança e a evidência de cada ligação, e os ciclos entre as unidades.

É o que a análise de arquitetura do Spock lê do índice em vez de varrer o texto dos arquivos: quem liga quem, por que classe de confiança e em que linhas. Uma
**unidade** é um módulo do índice (o do manifesto mais próximo, ``knowledge.modules``) ou, com ``under``, uma pasta de primeiro nível abaixo de ``under`` (as features de um
frontend) e cada pasta de ``also`` (``shared``). Uma **ligação** é o conjunto de arestas estruturais (``imports`` e ``uses``) de uma unidade para outra, com a contagem por classe
e até ``max_per_link`` arestas de exemplo, a mais firme primeiro, cada uma com o trecho onde o extrator a viu. Arquivo de teste não é origem de ligação.

O que este módulo não faz: não diz se uma ligação é permitida (camada, fronteira pública e módulo sem teste são regra de quem lê) e não calcula ciclo por conta própria, usa ``cycles``
(Tarjan, uma só implementação) sobre o grafo de unidades, sem as ligações ``ambiguous`` e ``broken``. Consultar nunca grava dados do projeto; a resposta inteira só depende do índice e sai
de ``Slice.results``. **Nenhum campo é probabilidade ou nota**: a confiança é a classe do índice e os números são contagens.
"""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import dataclass

from contracts.messages import BoundariesOptions
from knowledge.analysis import blind_spots, cycles, digraph, strength
from knowledge.analysis import slice as graph_slice
from knowledge.analysis.records import Edge, ProjectGraph
from knowledge.chunking import is_test_path

KIND = "boundaries"
MODULES = "modules"
FOLDERS = "folders"

# Quantos componentes cíclicos e nós de cada um a resposta lista pelo nome: um ciclo de muitas unidades não se lê, o tamanho e o exemplo dizem o que importa.
MAX_CYCLES_LISTED = 10
MAX_CYCLE_NODES = 20
# Um índice com mais unidades que isto é gerado ou engano; a lista de unidades sai cortada e o corte é dito.
MAX_UNITS = 500
FILES_CUT = "files_cut"
UNITS_CUT = "units_cut"
LINKS_CUT = "links_cut"
AMBIGUOUS_LEFT_OUT = "ambiguous_left_out"
EMPTY_FOLDERS = "empty_folders"

LIMITATIONS = (
    "A ligação entre unidades é a soma das relações entre arquivos (imports e uses) que o índice afirma ou marca ambiguous; ela diz que o código de uma unidade usa o de outra, não que um manifesto a declara.",
    "A classe de cada aresta vem do índice (extracted, inferred, ambiguous, broken): uma ligação ambiguous nunca entra nos ciclos e nunca é afirmada, os candidatos mostram o que ela pode ser.",
    "Cada ligação traz até maxPerLink arestas de exemplo, as mais firmes primeiro; as contagens por classe são as da ligação inteira.",
    "Arquivo de teste não é origem de ligação, e arquivo de linguagem sem extrator não aparece: o grafo é o do que o índice liga.",
)


@dataclass(frozen=True)
class _Unit:
    id: str
    files: int
    test_files: int
    manifest: str | None


def boundaries(index_root: str, project_id: str, options: BoundariesOptions) -> dict:
    """O grafo de unidades do projeto indexado, ou, sem índice, a mesma forma vazia com o ponto cego ``not_indexed``."""
    with graph_slice.open_slice(index_root, project_id) as found:
        if found is None:
            return _empty()
        return found.results.cached(KIND, _question(options), lambda: _measure(found, options))


def _question(options: BoundariesOptions) -> dict:
    return {"under": options.under, "also": list(options.also), "maxPerLink": options.max_per_link, "maxLinks": options.max_links}


def _empty() -> dict:
    spot = blind_spots.BlindSpot(blind_spots.NOT_INDEXED, "O projeto ainda não foi indexado: nada foi analisado.")
    return _shape(None, MODULES, [], [], cycles.summarize(cycles.Cycles((), {}), MAX_CYCLES_LISTED, MAX_CYCLE_NODES), {}, [spot])


def _measure(found: graph_slice.Slice, options: BoundariesOptions) -> dict:
    project = found.project()
    group_of = _folder_groups(options) if options.under else lambda path: project.modules[path]
    members: dict[str, list[str]] = {}
    for path in project.files:
        if (unit := group_of(path)) is not None:
            members.setdefault(unit, []).append(path)
    manifests = {} if options.under else found.manifests()
    units = [_Unit(unit, len(paths), sum(is_test_path(path) for path in paths), manifests.get(unit)) for unit, paths in sorted(members.items())]
    links, edges = _links(project, group_of)
    ordered = sorted(links.items(), key=lambda item: (-len(item[1]), item[0]))
    shown = ordered[: options.max_links]
    sampled = {pair: _sample(pair_edges, options.max_per_link) for pair, pair_edges in shown}
    spans = found.spans([edge for chosen in sampled.values() for edge in chosen])
    answer = [_link(pair, links[pair], sampled[pair], spans) for pair, _ in shown]
    structure = digraph.build(members, ((source, target) for (source, target), pair_edges in links.items() if any(digraph.counts(edge) for edge in pair_edges)))
    spots = _spots(found, project, options, units, len(ordered) - len(shown), edges)
    return _shape(found.revision, FOLDERS if options.under else MODULES, units[:MAX_UNITS], answer, cycles.summarize(cycles.find(structure), MAX_CYCLES_LISTED, MAX_CYCLE_NODES),
                  {"units": max(0, len(units) - MAX_UNITS), "links": max(0, len(ordered) - len(shown)), "filesNotLoaded": project.cut}, spots)


def _folder_groups(options: BoundariesOptions) -> Callable[[str], str | None]:
    """O arquivo vira a pasta de primeiro nível abaixo de ``under`` (arquivo solto nela não é de unidade nenhuma) ou a pasta de ``also`` que o contém; fora delas, ``None``."""
    under = options.under + "/"
    also = [(folder + "/", folder) for folder in options.also]

    def group(path: str) -> str | None:
        if path.startswith(under):
            first, slash, _ = path[len(under):].partition("/")
            return first if slash else None
        return next((folder for prefix, folder in also if path.startswith(prefix)), None)

    return group


def _links(project: ProjectGraph, group_of: Callable[[str], str | None]) -> tuple[dict[tuple[str, str], list[Edge]], int]:
    """As arestas estruturais entre unidades diferentes, por par (origem, destino), e quantas ficaram de fora por serem ambíguas ou quebradas."""
    found: dict[tuple[str, str], list[Edge]] = {}
    for edge in project.edges:
        if edge.kind not in digraph.STRUCTURAL or is_test_path(edge.source):
            continue
        origin, destination = group_of(edge.source), group_of(edge.target)
        if origin is not None and destination is not None and origin != destination:
            found.setdefault((origin, destination), []).append(edge)
    return found, sum(1 for edges in found.values() for edge in edges if not digraph.counts(edge))


def _sample(edges: list[Edge], limit: int) -> list[Edge]:
    """As ``limit`` arestas mais firmes (e, no empate, pelo caminho), para o exemplo ser o que a ligação tem de mais certo."""
    return sorted(edges, key=lambda edge: (-strength.rank(edge.confidence), edge.source, edge.target))[:limit]


def _link(pair: tuple[str, str], edges: list[Edge], sample: list[Edge], spans: dict) -> dict:
    by_class: dict[str, int] = {}
    for edge in edges:
        by_class[edge.confidence] = by_class.get(edge.confidence, 0) + 1
    return {
        "source": pair[0], "target": pair[1], "total": len(edges), "byConfidence": dict(sorted(by_class.items())),
        "edges": [_edge(edge, spans.get((edge.source, edge.target))) for edge in sample], "omitted": len(edges) - len(sample),
    }


def _edge(edge: Edge, span) -> dict:
    item = {
        "source": edge.source, "target": edge.target, "kind": edge.kind, "confidence": edge.confidence,
        "evidence": None if span is None else {"startLine": span.start_line, "endLine": span.end_line},
    }
    return {**item, "candidates": list(edge.candidates), "candidatesTotal": edge.candidates_total} if edge.confidence == strength.AMBIGUOUS else item


def _spots(found: graph_slice.Slice, project: ProjectGraph, options: BoundariesOptions, units: list[_Unit], links_omitted: int, left_out: int) -> list[blind_spots.BlindSpot]:
    dropped_files, dropped_edges = found.dropped()
    spots = list(blind_spots.from_graph(blind_spots.Observed(
        unmapped=tuple(sorted(found.unmapped_languages().items(), key=lambda item: (-item[1], item[0]))),
        dropped_files=dropped_files, dropped_edges=dropped_edges, languages=project.languages)))
    if project.cut:
        spots.append(blind_spots.BlindSpot(FILES_CUT, f"O índice tem {project.total_files} arquivos de código e a análise leu os {len(project.files)} primeiros por caminho: ligações e ciclos ignoram o resto."))
    if len(units) > MAX_UNITS:
        spots.append(blind_spots.BlindSpot(UNITS_CUT, f"O índice tem {len(units)} unidades e a resposta lista as {MAX_UNITS} primeiras por nome."))
    if links_omitted:
        spots.append(blind_spots.BlindSpot(LINKS_CUT, f"{links_omitted} ligação(ões) entre unidades ficaram fora da resposta (teto de {options.max_links}); as de menos arestas saem primeiro."))
    if left_out:
        spots.append(blind_spots.BlindSpot(AMBIGUOUS_LEFT_OUT, f"{left_out} relação(ões) ambígua(s) ou quebrada(s) entre unidades ficaram fora dos ciclos: o índice não afirma a ligação."))
    empty = [folder for folder in (options.under, *options.also) if options.under and not any(path.startswith(folder + "/") for path in project.files)]
    if empty:
        spots.append(blind_spots.BlindSpot(EMPTY_FOLDERS, "Nenhum arquivo de código do índice está nestas pastas: " + ", ".join(sorted(set(empty))) + "."))
    return spots


def _shape(revision: int | None, mode: str, units: list[_Unit], links: list[dict], found_cycles: dict, cut: dict, spots: list[blind_spots.BlindSpot]) -> dict:
    return {
        "graphRevision": revision,
        "mode": mode,
        "units": [{"id": unit.id, "files": unit.files, "testFiles": unit.test_files, "manifest": unit.manifest} for unit in units],
        "links": links,
        "cycles": found_cycles,
        "cut": {"units": cut.get("units", 0), "links": cut.get("links", 0), "filesNotLoaded": cut.get("filesNotLoaded", 0)},
        "blindSpots": [{"kind": spot.kind, "detail": spot.detail, "where": spot.where} for spot in spots],
        "limitations": list(LIMITATIONS),
    }
