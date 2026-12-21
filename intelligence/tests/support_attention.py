"""Montagem em memória do que a atenção cruza: o grafo do projeto, a evidência e os commits, sem passar pelo índice."""

from collections.abc import Iterable, Mapping

from knowledge.analysis import attention, centrality, cycles, digraph, history
from knowledge.analysis.records import Commit, Edge, ProjectGraph
from knowledge.code_metrics import FileMetrics, Standout


def project(files: Iterable[str], edges: Iterable[tuple[str, str] | tuple[str, str, str] | tuple[str, str, str, str]] = (),
            modules: Mapping[str, str] | None = None) -> ProjectGraph:
    """``(origem, destino[, tipo[, confianca]])``: a origem depende do destino. Sem módulos dados, cada arquivo é do módulo da pasta dele."""
    names = tuple(sorted(set(files)))
    found = tuple(Edge(item[0], item[1], item[2] if len(item) > 2 else "imports", item[3] if len(item) > 3 else "extracted") for item in edges)
    return ProjectGraph(names, dict(modules) if modules else {path: path.rpartition("/")[0] or "." for path in names}, found, ("typescript",), len(names))


def commit(day: str, *files: str) -> Commit:
    return Commit(day, tuple(sorted(files)))


def evidence(graph: ProjectGraph, commits: Iterable[Commit] = (), violations: Mapping[str, int] | None = None,
             pivots: int = centrality.PIVOTS, quality: Mapping[str, FileMetrics] | None = None) -> attention.Evidence:
    structure = digraph.dependencies(graph)
    code = [path for path in graph.files if "test" not in path]
    return attention.Evidence(
        project=graph, structure=structure, file_cycles=cycles.find(structure), module_cycles=cycles.find(digraph.between_modules(graph)),
        centrality=centrality.profile(structure, pivots), history=history.analyse(commits, code), violations=violations or {},
        quality=quality or {},
    )


def metrics(code_lines: int = 40, *, longest: tuple[str, int, int] | None = None, branches: tuple[str, int, int] | None = None,
            depth: tuple[str, int, int] | None = None, methods: int | None = 3, generated: bool = False) -> FileMetrics:
    """``(nome, linha, valor)`` por destaque; sem eles, o arquivo é pequeno e simples."""
    found = [Standout(*item) if item else None for item in (longest, branches, depth)]
    return FileMetrics(code_lines + 5, code_lines, methods, *found, generated=generated)
