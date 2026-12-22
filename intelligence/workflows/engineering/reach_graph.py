"""O corpo do grafo de impacto do resultado (``engineering.impact.graph.v2``): as dependências de um salto de cada arquivo citado, mais os
dependentes transitivos que o ``reach`` do motor alcança, com distância, força, pontos cegos, corte e frescor.

Só lê o índice e monta o dicionário; não decide se o grafo entra no resultado (isso é de ``contracts.engineering.graph_ok``) nem mexe no estado
da execução (isso é de ``dependencies``). Nada aqui é probabilidade: a força é a faixa que o ``reach`` já devolve.
"""

from __future__ import annotations

from collections.abc import Callable

from contracts.engineering import GRAPH_CLASSES, MAX_BLIND_DETAIL, MAX_BLIND_SPOTS, MAX_GRAPH_NEIGHBORS
from contracts.messages import ReachOptions
from knowledge import graph as knowledge_graph
from knowledge.analysis import blind_spots, strength
from knowledge.analysis.reach import reach

# Dois saltos: a régua da 4.2 mostrou que o terceiro custa mais tempo e perde precisão por item, e o grafo do resultado é uma leitura de apoio,
# gravada na execução, não a análise de impacto completa (essa é a ferramenta ``spock_impact``, que aceita até 6).
GRAPH_DEPTH = 2
OPTIONS = ReachOptions(depth=GRAPH_DEPTH)
# Quando a classe do caminho não está no vocabulário do contrato, vale a afirmação mais fraca que um extrator faz (como ``strength``).
_UNKNOWN_CLASS = strength.INFERRED
_NOT_READ = "O mapa não respondeu para este arquivo (tempo ou falha do índice): nada se sabe das relações dele."
_FAILED = "O mapa do índice não respondeu (índice indisponível ou com falha): nada se sabe das relações dos arquivos citados."


def read(index_root: str, project_id: str, paths: list[str], stop: Callable[[], bool]) -> dict:
    """
    O que o grafo tem além do cabeçalho (``schema``, ``source``, ``indexComplete`` e ``readAt`` são de quem grava). Um arquivo que o mapa leu
    ganha os dependentes até ``GRAPH_DEPTH``; um que ele não lê fica sem itens e com o estado que diz por quê. Quando ``stop`` responde
    verdadeiro, os arquivos que faltam saem ``notRead``, com um ponto cego por arquivo.
    """
    entries = knowledge_graph.of_files(index_root, project_id, paths, stop=stop)
    answers: list[dict] = []
    for position, entry in enumerate(entries):
        if entry["state"] != knowledge_graph.READ:
            continue
        if stop():
            entries[position] = knowledge_graph.not_read([entry["file"]])[0]
            continue
        answer = reach(index_root, project_id, [entry["file"]], OPTIONS)
        entry["dependents"] = dependents_of(answer, entry["file"])
        answers.append(answer)

    # Os que o mapa não lê também dizem o que não enxergam (sem extrator, fora do índice); os pontos cegos nunca ficam vazios.
    unread = [entry["file"] for entry in entries if entry["state"] not in (knowledge_graph.READ, knowledge_graph.NOT_READ)]
    if unread and not stop():
        answers.append(reach(index_root, project_id, unread, OPTIONS))
    missed = [entry["file"] for entry in entries if entry["state"] == knowledge_graph.NOT_READ]
    return _body(entries, answers, [blind_spot(blind_spots.NOT_INDEXED, _NOT_READ, name) for name in missed])


def unread(paths: list[str]) -> dict:
    """A leitura inteira falhou: nenhum arquivo foi lido, e o ponto cego diz isso para a análise inteira."""
    entries = knowledge_graph.not_read(paths)
    return _body(entries, [], [blind_spot(blind_spots.NOT_INDEXED, _FAILED, None)])


def dependents_of(answer: dict, seed: str) -> dict:
    """
    Os dependentes de uma semente, do mais perto e firme ao mais longe e fraco. ``total`` é quantos a travessia viu (os mostrados mais os que o
    teto cortou), e ``cut`` diz que o índice ou a travessia deixou dependentes de fora.
    """
    ordered = sorted(
        answer["affected"], key=lambda item: (item["distance"], strength.order(item["strength"]), item["kind"], item["file"])
    )
    omitted = answer["cut"]["omitted"]
    index_cut = any(spot["kind"] == blind_spots.DEPENDENTS_CUT and spot["where"] == seed for spot in answer["blindSpots"])
    return {
        "total": len(ordered) + omitted,
        "cut": index_cut or omitted > 0,
        "items": [graph_node(item) for item in ordered[:MAX_GRAPH_NEIGHBORS]],
    }


def graph_node(item: dict) -> dict:
    confidence = item["pathConfidence"]
    return {
        "file": item["file"],
        "kind": item["kind"],
        "distance": item["distance"],
        "strength": item["strength"],
        "pathConfidence": confidence if confidence in GRAPH_CLASSES else _UNKNOWN_CLASS,
        # O arquivo de que este depende no último salto: com ele e a distância o leitor refaz o caminho sem a rota inteira.
        "via": item["path"][-2],
    }


def _body(entries: list[dict], answers: list[dict], extra_spots: list[dict]) -> dict:
    return {
        "depth": GRAPH_DEPTH,
        "graphRevision": next((answer["graphRevision"] for answer in answers if answer["graphRevision"] is not None), None),
        "files": entries,
        "cut": _merge_cuts([answer["cut"] for answer in answers]),
        "blindSpots": merge_spots([spot for answer in answers for spot in answer["blindSpots"]] + extra_spots),
        "stale": _merge_stale([answer["stale"] for answer in answers]),
    }


def _merge_cuts(cuts: list[dict]) -> dict:
    by_depth: dict[int, int] = {}
    for cut in cuts:
        for step in cut["byDepth"]:
            by_depth[step["depth"]] = by_depth.get(step["depth"], 0) + step["omitted"]
    by_total = sum(cut["byTotal"] for cut in cuts)
    return {
        "byDepth": [{"depth": depth, "omitted": by_depth[depth]} for depth in sorted(by_depth)],
        "byTotal": by_total,
        "omitted": by_total + sum(by_depth.values()),
    }


def merge_spots(spots: list[dict]) -> list[dict]:
    """Sem repetição (o mesmo ponto cego sai de cada semente), na ordem em que apareceram, e com o excesso contado em uma linha."""
    unique: dict[tuple, dict] = {}
    for spot in spots:
        unique.setdefault((spot["kind"], spot["detail"], spot["where"]), blind_spot(spot["kind"], spot["detail"], spot["where"]))
    merged = list(unique.values())
    if len(merged) <= MAX_BLIND_SPOTS:
        return merged
    left = len(merged) - (MAX_BLIND_SPOTS - 1)
    return [*merged[: MAX_BLIND_SPOTS - 1], blind_spot(blind_spots.MORE, f"Mais {left} ponto(s) cego(s) não listados aqui.", None)]


def blind_spot(kind: str, detail: str, where: str | None) -> dict:
    clipped = detail if len(detail) <= MAX_BLIND_DETAIL else detail[: MAX_BLIND_DETAIL - 1].rstrip() + "…"
    return {"kind": kind, "detail": clipped, "where": where}


def _merge_stale(answers: list[dict]) -> dict:
    files = list(dict.fromkeys(name for stale in answers for name in stale["files"]))
    return {"checked": bool(answers) and all(stale["checked"] for stale in answers), "files": files}
