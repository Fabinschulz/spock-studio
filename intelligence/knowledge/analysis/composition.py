"""Do que cada módulo é feito: os arquivos de código por linguagem (com e sem extrator), e as relações entre arquivos do próprio módulo por classe de confiança.

É o que a visão geral do Spock acrescenta a ``boundaries``: lá estão as ligações **entre** módulos, aqui o que há **dentro** deles e quanto do código o mapa
de fato lê. O grafo é o mesmo (arestas estruturais, ``imports`` e ``uses``, com origem fora de teste) e a resposta só depende do índice, então sai de ``Slice.results``.
**Nenhum campo é probabilidade ou nota**: a confiança é a classe do índice e os números são contagens.
"""

from __future__ import annotations

from collections import Counter

from knowledge import graph
from knowledge.analysis import blind_spots, digraph
from knowledge.analysis import slice as graph_slice
from knowledge.chunking import is_test_path

KIND = "composition"
# Os mesmos tetos de ``boundaries``: quem passa deles tem índice gerado ou engano, e o corte é dito.
MAX_MODULES = 500
FILES_CUT = "files_cut"
MODULES_CUT = "modules_cut"

LIMITATIONS = (
    "Só entram arquivos de código: os de linguagem com extrator (mapped) e os de linguagem conhecida que nenhum extrator lê. Documentação, dados e configuração ficam de fora.",
    "As relações contadas são as estruturais (imports e uses) com origem em arquivo que não é de teste; a classe é a do índice, não uma probabilidade.",
    "Linguagem sem extrator não tem relação: o que depende de um arquivo dela, ou de quem ele depende, não aparece.",
)


def composition(index_root: str, project_id: str) -> dict:
    """A composição por módulo do projeto indexado, ou, sem índice, a mesma forma vazia com o ponto cego ``not_indexed``."""
    with graph_slice.open_slice(index_root, project_id) as found:
        if found is None:
            spot = blind_spots.BlindSpot(blind_spots.NOT_INDEXED, "O projeto ainda não foi indexado: nada foi analisado.")
            return _shape(None, [], {}, {"modules": 0, "filesNotLoaded": 0}, [spot])
        return found.results.cached(KIND, {}, lambda: _measure(found))


def _measure(found: graph_slice.Slice) -> dict:
    project = found.project()
    rows = found.inventory()
    modules: dict[str, dict] = {}
    for path, module, language, dropped in rows:
        name, mapped = (language, True) if language in graph_slice.CODE_LANGUAGES else (graph.unmapped_name(path, language), False)
        if name is None:
            continue
        unit = modules.setdefault(module or graph.ROOT_MODULE, {"languages": Counter(), "tests": 0, "relations": Counter(), "edgesCut": 0})
        unit["languages"][name, mapped] += 1
        unit["tests"] += is_test_path(path)
        unit["edgesCut"] += dropped > 0
    total: Counter = Counter()
    for edge in project.edges:
        if edge.kind not in digraph.STRUCTURAL or is_test_path(edge.source):
            continue
        total[edge.confidence] += 1
        origin = project.modules[edge.source]
        if origin == project.modules[edge.target] and origin in modules:
            modules[origin]["relations"][edge.confidence] += 1
    manifests = found.manifests()
    ordered = sorted(modules.items(), key=lambda item: (-sum(item[1]["languages"].values()), item[0]))
    spots = _spots(found, project, len(modules))
    cut = {"modules": max(0, len(modules) - MAX_MODULES), "filesNotLoaded": project.cut}
    return _shape(found.revision, [_module(name, unit, manifests.get(name)) for name, unit in ordered[:MAX_MODULES]], total, cut, spots)


def _module(name: str, unit: dict, manifest: str | None) -> dict:
    languages = sorted(unit["languages"].items(), key=lambda item: (-item[1], item[0]))
    return {
        "id": name,
        "manifest": manifest,
        "files": sum(unit["languages"].values()),
        "testFiles": unit["tests"],
        "languages": [{"language": language, "files": files, "mapped": mapped} for (language, mapped), files in languages],
        "relations": dict(sorted(unit["relations"].items())),
        "edgesCut": unit["edgesCut"],
    }


def _spots(found: graph_slice.Slice, project, modules: int) -> list[blind_spots.BlindSpot]:
    dropped_files, dropped_edges = found.dropped()
    spots = list(blind_spots.from_graph(blind_spots.Observed(
        unmapped=tuple(sorted(found.unmapped_languages().items(), key=lambda item: (-item[1], item[0]))),
        dropped_files=dropped_files, dropped_edges=dropped_edges, languages=project.languages)))
    if project.cut:
        spots.append(blind_spots.BlindSpot(FILES_CUT, f"O índice tem {project.total_files} arquivos de código e as relações contadas são as dos {len(project.files)} primeiros por caminho."))
    if modules > MAX_MODULES:
        spots.append(blind_spots.BlindSpot(MODULES_CUT, f"O índice tem {modules} módulos e a resposta lista os {MAX_MODULES} com mais arquivos."))
    return spots


def _shape(revision: int | None, modules: list[dict], relations, cut: dict, spots: list[blind_spots.BlindSpot]) -> dict:
    return {
        "graphRevision": revision,
        "modules": modules,
        "relations": dict(sorted(relations.items())),
        "cut": cut,
        "blindSpots": [{"kind": spot.kind, "detail": spot.detail, "where": spot.where} for spot in spots],
        "limitations": list(LIMITATIONS),
    }
