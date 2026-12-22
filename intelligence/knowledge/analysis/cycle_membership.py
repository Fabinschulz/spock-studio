"""Os ciclos de dependência que passam por arquivos dados.

Os ciclos são os de ``cycles.find`` sobre ``digraph.dependencies`` (os mesmos da atenção: só relações que o índice afirma), sem a centralidade e o histórico que a
atenção calcula junto. O que se calcula é do projeto inteiro e fica guardado por revisão (``Slice.results``): pedir os ciclos de outro arquivo no mesmo índice não
refaz a leitura. Cada ciclo mostrado vem com o menor caminho que sai do arquivo pedido e volta a ele. Só lê o índice.
"""

from __future__ import annotations

from collections.abc import Sequence
from datetime import UTC, datetime

from knowledge.analysis import blind_spots, cycles, digraph, survey
from knowledge.analysis import slice as graph_slice

KIND = "cycles"
# Quantos ciclos e quantos arquivos de cada a resposta lista pelo nome; o tamanho sempre vai inteiro.
MAX_LISTED = 10
MAX_NODES = 20

LIMITATIONS = (
    "Só contam relações estruturais (imports e uses) que o índice afirma; relação ambígua e de teste ficam de fora.",
    "Um ciclo que passa por uma relação uses depende do nome do tipo que o mapa ligou (classe inferred): o exemplo mostra o caminho para conferir.",
    "O exemplo é um dos menores ciclos que passam pelo arquivo, não todos os ciclos do grupo.",
)


def through(index_root: str, project_id: str, files: Sequence[str]) -> dict:
    """Os grupos em ciclo que contêm algum de ``files``, do maior para o menor."""
    with graph_slice.open_slice(index_root, project_id) as found:
        if found is None:
            spot = blind_spots.BlindSpot(blind_spots.NOT_INDEXED, "O projeto ainda não foi indexado: nada foi analisado.")
            return _answer({"graphRevision": None, "components": [], "blindSpots": [_spot(spot)]}, files)
        return _answer(found.results.cached(KIND, {}, lambda: _measure(found)), files)


def _measure(found: graph_slice.Slice) -> dict:
    project = found.project()
    structure = digraph.dependencies(project)
    components = []
    for component in cycles.find(structure).components:
        local = {node: number for number, node in enumerate(component.nodes)}
        position = structure.position()
        components.append({
            "nodes": list(component.nodes),
            "edges": [
                [local[node], local[structure.nodes[successor]]]
                for node in component.nodes for successor in structure.successors[position[node]] if structure.nodes[successor] in local
            ],
        })
    dropped_files, dropped_edges = found.dropped()
    observed = blind_spots.Observed(
        unmapped=tuple(sorted(found.unmapped_languages().items(), key=lambda item: (-item[1], item[0]))), dropped_files=dropped_files,
        dropped_edges=dropped_edges, languages=project.languages,
    )
    spots = list(blind_spots.from_graph(observed))
    if project.cut:
        spots.append(blind_spots.BlindSpot(survey.FILES_CUT, f"O índice tem {project.total_files} arquivos de código e a análise leu os {len(project.files)} primeiros por caminho: ciclo que passa pelo resto não aparece."))
    left_out = sum(1 for edge in project.edges if edge.kind in digraph.STRUCTURAL and not digraph.counts(edge))
    if left_out:
        spots.append(blind_spots.BlindSpot(survey.AMBIGUOUS_LEFT_OUT, f"{left_out} relação(ões) estrutural(is) ambígua(s) ou quebrada(s) ficaram fora dos ciclos."))
    return {"graphRevision": found.revision, "components": components, "blindSpots": [_spot(spot) for spot in spots]}


def _answer(shape: dict, files: Sequence[str]) -> dict:
    wanted = sorted(set(files))
    matched = [(component, [file for file in wanted if file in set(component["nodes"])]) for component in shape["components"]]
    matched = [(component, anchors) for component, anchors in matched if anchors]
    return {
        "graphRevision": shape["graphRevision"],
        "generatedAt": datetime.now(UTC).isoformat(timespec="seconds").replace("+00:00", "Z"),
        "cycles": {
            "total": len(matched),
            "omitted": max(0, len(matched) - MAX_LISTED),
            "components": [_component(component, anchors) for component, anchors in matched[:MAX_LISTED]],
        },
        "blindSpots": shape["blindSpots"],
        "limitations": list(LIMITATIONS),
    }


def _component(component: dict, anchors: list[str]) -> dict:
    nodes = component["nodes"]
    graph = digraph.build(nodes, ((nodes[source], nodes[target]) for source, target in component["edges"]))
    position = graph.position()
    path = cycles.shortest_through(graph, set(range(len(graph))), position[anchors[0]]) or ()
    ordered = [*anchors, *(node for node in nodes if node not in set(anchors))]
    return {
        "size": len(nodes),
        "nodes": ordered[:MAX_NODES],
        "nodesOmitted": max(0, len(nodes) - MAX_NODES),
        "example": [graph.nodes[index] for index in path],
    }


def _spot(spot: blind_spots.BlindSpot) -> dict:
    return {"kind": spot.kind, "detail": spot.detail, "where": spot.where}
