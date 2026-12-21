"""O grafo dirigido em memória que ciclo e centralidade percorrem: nós numerados e listas de sucessores e de predecessores, sem banco e sem dependência nova.

A aresta ``a -> b`` quer dizer que ``a`` depende de ``b`` (a mesma direção de ``records.Edge``). Numerar os nós de 0 a n-1, em ordem de caminho, faz do
resultado de qualquer algoritmo uma função só do grafo: o mesmo índice dá a mesma ordem e os mesmos números. As funções de montagem escolhem **quais**
relações contam: dependência estrutural (``imports`` e ``uses``) entre arquivos, sem a que o índice marcou ``ambiguous`` ou ``broken``, e a mesma
dependência agregada por módulo. ``tests`` fica de fora de ambas: o teste depende do código, e contar essa aresta faria todo arquivo testado parecer
mais central e todo teste parecer parte de ciclo.
"""

from __future__ import annotations

from collections.abc import Iterable, Mapping
from dataclasses import dataclass

from knowledge.analysis import strength
from knowledge.analysis.records import Edge, ProjectGraph
from knowledge.structure import IMPORTS, USES

# As relações que levam dependência entre arquivos e que formam ciclo.
STRUCTURAL = (IMPORTS, USES)


@dataclass(frozen=True)
class Digraph:
    """``nodes`` em ordem de caminho; ``successors[i]`` e ``predecessors[i]`` guardam os índices vizinhos, ordenados e sem repetição."""

    nodes: tuple[str, ...]
    successors: tuple[tuple[int, ...], ...]
    predecessors: tuple[tuple[int, ...], ...]

    def __len__(self) -> int:
        return len(self.nodes)

    @property
    def edge_count(self) -> int:
        return sum(len(found) for found in self.successors)

    def position(self) -> Mapping[str, int]:
        return {node: index for index, node in enumerate(self.nodes)}


def build(nodes: Iterable[str], edges: Iterable[tuple[str, str]]) -> Digraph:
    """Os nós (ordenados, sem repetição) e as arestas ``(origem, destino)``; uma aresta repetida vale uma, e uma que cita nó fora da lista some."""
    ordered = tuple(sorted(set(nodes)))
    position = {node: index for index, node in enumerate(ordered)}
    successors: list[set[int]] = [set() for _ in ordered]
    predecessors: list[set[int]] = [set() for _ in ordered]
    for source, target in edges:
        if source in position and target in position:
            successors[position[source]].add(position[target])
            predecessors[position[target]].add(position[source])
    return Digraph(ordered, tuple(tuple(sorted(found)) for found in successors), tuple(tuple(sorted(found)) for found in predecessors))


def dependencies(project: ProjectGraph) -> Digraph:
    """Os arquivos do projeto e a dependência estrutural entre eles."""
    return build(project.files, ((edge.source, edge.target) for edge in project.edges if counts(edge)))


def between_modules(project: ProjectGraph) -> Digraph:
    """Os módulos do projeto (``documents.module``) e a dependência de um para outro: uma relação entre arquivos de módulos diferentes."""
    modules = project.modules
    return build(modules.values(), ((modules[edge.source], modules[edge.target]) for edge in project.edges if counts(edge) and modules[edge.source] != modules[edge.target]))


def counts(edge: Edge) -> bool:
    """Se a aresta entra no grafo de dependência: relação estrutural que o índice afirma (``ambiguous`` e ``broken`` ficam de fora)."""
    return edge.kind in STRUCTURAL and edge.confidence not in (strength.AMBIGUOUS, strength.BROKEN)
