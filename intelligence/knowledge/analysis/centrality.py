"""A centralidade de cada nó de um grafo de dependência: grau, PageRank e betweenness aproximado, em Python puro e determinísticos.

Funções puras sobre ``digraph.Digraph`` (a aresta ``a -> b`` é "``a`` depende de ``b``", então o que muitos usam é o que recebe PageRank e passa por
caminhos). Sem ``networkx`` nem ``igraph``: nenhuma dependência nativa nova (DD-PBI-3), e o que a fase 2 mediu com ``networkx`` (documento 11,
seção 6) é da mesma ordem aqui. Nada daqui vira probabilidade: os números ordenam nós dentro de um projeto e não se comparam entre projetos; quem
os transforma em faixa é ``attention``. O mesmo índice dá os mesmos números: nenhuma etapa sorteia.
"""

from __future__ import annotations

from dataclasses import dataclass

from knowledge.analysis.digraph import Digraph

# Amortecimento do PageRank: a chance de seguir uma dependência em vez de recomeçar de um nó qualquer. 0,85 é o valor do artigo original e o padrão do
# ``networkx`` que a fase 2 mediu, e fica igual para os números poderem ser comparados.
DAMPING = 0.85
# Tolerância por nó, como no ``networkx``: o laço para quando a soma das diferenças entre duas iterações fica abaixo de ``n * TOLERANCE``.
TOLERANCE = 1e-6
# O teto de iterações. Um grafo de dependência converge em dezenas; quem chega ao teto sai com ``converged = False`` e a resposta diz isso.
MAX_ITERATIONS = 100
# Quantos nós de partida o betweenness aproximado usa. Com 100 o erro de ordem fica pequeno nos nós do topo (Brandes e Pich, 2007) e o custo é de 100
# larguras, não de ``n``; em 10 mil nós a fase 2 mediu 1,1 a 3,1 s com ``networkx``.
PIVOTS = 100
# A semente da amostragem dos pivôs. Não há sorteio: os pivôs são nós espaçados por igual na ordem de caminho, e a semente só desloca o primeiro deles.
# Fixa, para o mesmo índice dar sempre o mesmo resultado; trocá-la é uma decisão e muda os números.
PIVOT_SEED = 20_261_221


@dataclass(frozen=True)
class PageRank:
    """``scores`` soma 1; ``iterations`` e ``converged`` dizem se o laço parou pela tolerância ou pelo teto."""

    scores: tuple[float, ...]
    iterations: int
    converged: bool


@dataclass(frozen=True)
class Profile:
    """Tudo o que se mede de cada nó, por índice de ``Digraph``: grau, PageRank e betweenness, e a posição (1 é o maior) em cada um dos dois últimos."""

    in_degree: tuple[int, ...]
    out_degree: tuple[int, ...]
    pagerank: PageRank
    pagerank_position: tuple[int, ...]
    betweenness: tuple[float, ...]
    betweenness_position: tuple[int, ...]
    pivots: int


def profile(graph: Digraph, pivots: int = PIVOTS) -> Profile:
    ranks = pagerank(graph)
    between = betweenness(graph, pivots)
    return Profile(
        in_degree=tuple(len(found) for found in graph.predecessors),
        out_degree=tuple(len(found) for found in graph.successors),
        pagerank=ranks,
        pagerank_position=positions(ranks.scores),
        betweenness=between,
        betweenness_position=positions(between),
        pivots=min(pivots, len(graph)),
    )


def positions(values: tuple[float, ...]) -> tuple[int, ...]:
    """A posição de cada índice do maior valor para o menor (1 é o maior); empate pelo índice, para a ordem não depender de nada além do grafo."""
    ordered = sorted(range(len(values)), key=lambda index: (-values[index], index))
    found = [0] * len(values)
    for position, index in enumerate(ordered, start=1):
        found[index] = position
    return tuple(found)


def pagerank(graph: Digraph, damping: float = DAMPING, tolerance: float = TOLERANCE, max_iterations: int = MAX_ITERATIONS) -> PageRank:
    """
    PageRank por iteração de potência. Um nó sem dependências (``dangling``: biblioteca de base, arquivo de constantes) não tem para onde mandar o que
    recebeu, e essa massa é repartida por igual entre todos os nós a cada iteração, o que mantém a soma em 1.
    """
    count = len(graph)
    if count == 0:
        return PageRank((), 0, True)
    rank = [1.0 / count] * count
    out_degree = [len(found) for found in graph.successors]
    dangling = [index for index, degree in enumerate(out_degree) if degree == 0]
    base = (1.0 - damping) / count
    for iteration in range(1, max_iterations + 1):
        lost = damping * sum(rank[index] for index in dangling) / count
        fresh = [base + lost] * count
        for index, targets in enumerate(graph.successors):
            if targets:
                share = damping * rank[index] / out_degree[index]
                for target in targets:
                    fresh[target] += share
        error = sum(abs(new - old) for new, old in zip(fresh, rank, strict=True))
        rank = fresh
        if error < count * tolerance:
            return PageRank(tuple(rank), iteration, True)
    return PageRank(tuple(rank), max_iterations, False)


def pivot_nodes(count: int, pivots: int = PIVOTS, seed: int = PIVOT_SEED) -> tuple[int, ...]:
    """Os nós de partida: todos quando ``pivots`` cobre o grafo, senão ``pivots`` nós espaçados por igual, deslocados pela semente."""
    if pivots >= count:
        return tuple(range(count))
    step = count // pivots
    start = seed % step
    return tuple(start + number * count // pivots for number in range(pivots))


def betweenness(graph: Digraph, pivots: int = PIVOTS) -> tuple[float, ...]:
    """
    Quantos caminhos mínimos entre pares de nós passam por cada nó, estimado por Brandes a partir de ``pivot_nodes``: cada pivô soma o que sua largura
    encontra, e a soma é escalada por ``n / pivôs`` para ficar na escala do valor exato (que é o resultado quando os pivôs são todos os nós).
    """
    count = len(graph)
    if count == 0:
        return ()
    chosen = pivot_nodes(count, pivots)
    total = [0.0] * count
    for source in chosen:
        _accumulate(graph, source, total)
    scale = count / len(chosen)
    return tuple(value * scale for value in total)


def _accumulate(graph: Digraph, source: int, total: list[float]) -> None:
    """Uma passada de Brandes: a largura conta os caminhos mínimos até cada nó e a volta reparte, de trás para a frente, o que cada nó intermedia."""
    count = len(graph)
    distance = [-1] * count
    paths = [0] * count
    distance[source] = 0
    paths[source] = 1
    order = [source]
    for node in order:
        step = distance[node] + 1
        for nxt in graph.successors[node]:
            if distance[nxt] < 0:
                distance[nxt] = step
                order.append(nxt)
            if distance[nxt] == step:
                paths[nxt] += paths[node]
    delta = [0.0] * count
    for node in reversed(order):
        if distance[node] == 0:
            continue
        credit = (1.0 + delta[node]) / paths[node]
        before = distance[node] - 1
        for prior in graph.predecessors[node]:
            if distance[prior] == before:
                delta[prior] += paths[prior] * credit
        total[node] += delta[node]

