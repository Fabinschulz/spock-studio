import random
import sqlite3
import time
import tracemalloc

random.seed(11)


def build(n, degree):
    """Grafo com concentradores (ligacao preferencial): poucos arquivos recebem centenas de dependentes, como numa base de entidades."""
    targets = [0]
    edges = set()
    for node in range(1, n):
        for _ in range(degree):
            other = random.choice(targets) if random.random() < 0.7 else random.randrange(node)
            if other != node:
                edges.add((node, other))
                targets.append(other)
        targets.append(node)
    return sorted(edges)


for n, degree in ((10_000, 4), (10_000, 12), (50_000, 8)):
    edges = build(n, degree)
    conn = sqlite3.connect(":memory:")
    conn.execute("CREATE TABLE edges(source INTEGER, target INTEGER)")
    conn.executemany("INSERT INTO edges VALUES (?,?)", edges)
    conn.execute("CREATE INDEX ix_target ON edges(target)")
    conn.execute("CREATE INDEX ix_source ON edges(source)")
    hubs = [row[0] for row in conn.execute("SELECT target FROM edges GROUP BY target ORDER BY COUNT(*) DESC LIMIT 3")]
    seeds = hubs + random.sample(range(n), 5)
    result = {"nos": n, "arestas": len(edges), "maiorEntrada": conn.execute("SELECT COUNT(*) c FROM edges GROUP BY target ORDER BY c DESC LIMIT 1").fetchone()[0]}
    for depth in (3, 6):
        timings, sizes = [], []
        for seed in seeds:
            started = time.perf_counter()
            rows = conn.execute(
                """WITH RECURSIVE impact(node, depth) AS (
                       SELECT ?, 0
                       UNION
                       SELECT e.source, impact.depth + 1 FROM edges e JOIN impact ON e.target = impact.node WHERE impact.depth < ?
                   ) SELECT COUNT(DISTINCT node) FROM impact""", (seed, depth)).fetchone()[0]
            timings.append(time.perf_counter() - started)
            sizes.append(rows)
        result[f"cte_prof{depth}_ms_medio"] = round(1000 * sum(timings) / len(timings), 1)
        result[f"cte_prof{depth}_ms_max"] = round(1000 * max(timings), 1)
        result[f"cte_prof{depth}_tamanho_max"] = max(sizes)
    tracemalloc.start()
    started = time.perf_counter()
    reverse = {}
    for source, target in edges:
        reverse.setdefault(target, []).append(source)
    seen = {hubs[0]}
    frontier = [hubs[0]]
    while frontier:
        nxt = []
        for node in frontier:
            for dep in reverse.get(node, ()):
                if dep not in seen:
                    seen.add(dep)
                    nxt.append(dep)
        frontier = nxt
    result["bfs_memoria_hub_ms"] = round(1000 * (time.perf_counter() - started), 1)
    result["bfs_memoria_pico_MiB"] = round(tracemalloc.get_traced_memory()[1] / 2**20, 1)
    tracemalloc.stop()
    print(result)
