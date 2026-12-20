"""Custo dos algoritmos de analise em memoria sobre um grafo denso sintetico (ligacao preferencial), so para a prova de conceito."""
import random
import time
import tracemalloc

import networkx as nx

random.seed(11)


def build(n, degree):
    targets = [0]
    graph = nx.DiGraph()
    graph.add_nodes_from(range(n))
    for node in range(1, n):
        for _ in range(degree):
            other = random.choice(targets) if random.random() < 0.7 else random.randrange(node)
            if other != node:
                graph.add_edge(node, other)
                targets.append(other)
        targets.append(node)
    return graph


def timed(label, function):
    tracemalloc.start()
    started = time.perf_counter()
    result = function()
    seconds = time.perf_counter() - started
    peak = tracemalloc.get_traced_memory()[1] / 2**20
    tracemalloc.stop()
    return label, round(seconds, 2), round(peak, 1), result


for n, degree in ((10_000, 4), (10_000, 12)):
    graph = build(n, degree)
    print(f"nos={n} arestas={graph.number_of_edges()}")
    rows = [
        timed("pagerank", lambda graph=graph: len(nx.pagerank(graph, max_iter=100))),
        timed("componentes fortes (Tarjan)", lambda graph=graph: sum(1 for c in nx.strongly_connected_components(graph) if len(c) > 1)),
        timed("betweenness aproximado k=100", lambda graph=graph: len(nx.betweenness_centrality(graph, k=100, seed=1))),
        timed("comunidades (Louvain)", lambda graph=graph: len(nx.community.louvain_communities(graph.to_undirected(), seed=1))),
    ]
    for label, seconds, peak, result in rows:
        print(f"  {label}: {seconds} s, pico {peak} MiB, resultado {result}")
