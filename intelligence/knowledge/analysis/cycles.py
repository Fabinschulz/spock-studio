"""Os ciclos de dependência: componentes fortemente conexos (Tarjan, iterativo) e um ciclo curto de cada um para mostrar.

Função pura sobre ``digraph.Digraph``, igual para o grafo de arquivos e para o de módulos. **Iterativo de propósito**: um projeto de 10 mil arquivos
ou mais tem cadeias de dependência mais fundas que o limite de recursão do Python, e a versão recursiva estoura a pilha nele. Um componente é ciclo
quando tem dois nós ou mais, ou um nó que depende de si mesmo; um nó sozinho sem laço não é. Não sabe de banco, de contrato nem de faixa de atenção.
"""

from __future__ import annotations

from collections import deque
from collections.abc import Mapping
from dataclasses import dataclass

from knowledge.analysis.digraph import Digraph

# Quantos nós, em ordem de caminho, são tentados como ponto de partida do ciclo de exemplo. O ciclo mínimo do componente pediria uma largura a partir de
# todos os nós; poucos pontos de partida dão um ciclo curto, que é o que o exemplo mostra, por uma fração do custo.
EXAMPLE_STARTS = 3


@dataclass(frozen=True)
class Component:
    """``nodes`` em ordem de caminho; ``example`` é um ciclo de ``nodes`` (cada nó depende do seguinte, e o último do primeiro)."""

    nodes: tuple[str, ...]
    example: tuple[str, ...]

    @property
    def size(self) -> int:
        return len(self.nodes)


@dataclass(frozen=True)
class Cycles:
    """Os componentes cíclicos, do maior para o menor, e em qual deles cada nó está."""

    components: tuple[Component, ...]
    member: Mapping[str, int]

    def of(self, node: str) -> Component | None:
        found = self.member.get(node)
        return None if found is None else self.components[found]


def find(graph: Digraph) -> Cycles:
    """Os ciclos de ``graph``: maior primeiro, e em empate pelo primeiro caminho. Dois ciclos que se tocam num nó são o mesmo componente."""
    found = [
        Component(tuple(graph.nodes[index] for index in sorted(members)), _example(graph, members))
        for members in _strongly_connected(graph) if len(members) > 1 or members[0] in graph.successors[members[0]]
    ]
    found.sort(key=lambda component: (-component.size, component.nodes))
    return Cycles(tuple(found), {node: number for number, component in enumerate(found) for node in component.nodes})


def summarize(found: Cycles, listed: int, nodes: int) -> dict:
    """Os ``listed`` maiores componentes de ``found`` como a resposta os mostra: o tamanho, os ``nodes`` primeiros nós, o que ficou de fora e o ciclo de exemplo."""
    shown = found.components[:listed]
    return {
        "total": len(found.components),
        "omitted": len(found.components) - len(shown),
        "components": [
            {"size": component.size, "nodes": list(component.nodes[:nodes]), "nodesOmitted": max(0, component.size - nodes), "example": list(component.example)}
            for component in shown
        ],
    }


def _strongly_connected(graph: Digraph) -> list[list[int]]:
    """Tarjan sem recursão: a pilha de trabalho guarda ``(nó, posição da próxima aresta)``, o que a chamada recursiva guardaria na pilha do Python."""
    count = len(graph)
    order = [-1] * count
    low = [0] * count
    on_stack = [False] * count
    stack: list[int] = []
    components: list[list[int]] = []
    clock = 0
    for root in range(count):
        if order[root] != -1:
            continue
        order[root] = low[root] = clock
        clock += 1
        stack.append(root)
        on_stack[root] = True
        work = [(root, 0)]
        while work:
            node, position = work.pop()
            neighbors = graph.successors[node]
            if position < len(neighbors):
                work.append((node, position + 1))
                nxt = neighbors[position]
                if order[nxt] == -1:
                    order[nxt] = low[nxt] = clock
                    clock += 1
                    stack.append(nxt)
                    on_stack[nxt] = True
                    work.append((nxt, 0))
                elif on_stack[nxt]:
                    low[node] = min(low[node], order[nxt])
                continue
            if low[node] == order[node]:
                members = []
                while True:
                    member = stack.pop()
                    on_stack[member] = False
                    members.append(member)
                    if member == node:
                        break
                components.append(members)
            if work:
                parent = work[-1][0]
                low[parent] = min(low[parent], low[node])
    return components


def _example(graph: Digraph, members: list[int]) -> tuple[str, ...]:
    """O menor ciclo que passa por um dos primeiros ``EXAMPLE_STARTS`` nós do componente (empate: o de menor caminho)."""
    inside = set(members)
    found = [cycle for start in sorted(members)[:EXAMPLE_STARTS] if (cycle := _shortest_through(graph, inside, start)) is not None]
    return tuple(graph.nodes[index] for index in min(found, key=len))


def _shortest_through(graph: Digraph, inside: set[int], start: int) -> tuple[int, ...] | None:
    """Largura a partir de ``start`` dentro do componente até um nó que depende de ``start``: o caminho achado, fechado pela aresta de volta, é o menor ciclo por ele."""
    parent: dict[int, int | None] = {start: None}
    queue = deque([start])
    while queue:
        node = queue.popleft()
        if start in graph.successors[node]:
            path = [node]
            while parent[path[-1]] is not None:
                path.append(parent[path[-1]])
            return tuple(reversed(path))
        for nxt in graph.successors[node]:
            if nxt in inside and nxt not in parent:
                parent[nxt] = node
                queue.append(nxt)
    return None
