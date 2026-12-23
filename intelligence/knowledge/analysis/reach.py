"""O impacto transitivo de arquivos: a composição que abre a fatia, atravessa, junta os pontos cegos e monta a resposta do contrato lógico.

``direction`` escolhe o sentido: ``in`` (padrão) é quem depende das sementes, ``out`` é de quem elas dependem e ``both`` são as duas travessias, cada uma em
sua lista (não é um passeio sem direção). Sem ``direction`` ou com ``in`` a resposta é a de sempre, sem campo novo; nos outros, ``direction``, ``dependencies``
e ``dependenciesCut`` se somam a ela.

A forma da resposta é a da seção 5 do documento 6 (``graphRevision``, ``generatedAt``, ``depth``, ``seeds``, ``affected``, ``tests``, ``cut``,
``blindSpots``, ``stale``), com ``limitations`` para dizer o que esta versão ainda não calcula. Nenhum campo é número de probabilidade: a força é uma
faixa nomeada (``strong``, ``probable``, ``possible``) pela menor classe do caminho.

Limites desta versão, ditos em ``limitations`` em toda resposta: a semente é arquivo (símbolo, contrato e diff ficam para depois); pontos de entrada,
capacidades e sinais de atenção não saem daqui (são de ``entry_reach``, que lê o fecho por arquivo ao contrário, e de ``survey``); testes por histórico
não são calculados; ``tests`` traz só os testes que a própria travessia alcançou. Consultar nunca grava dados do projeto: a única gravação é a da travessia no cache de resultados (``knowledge.analysis.cache``).
"""

from __future__ import annotations

from collections.abc import Callable, Sequence
from datetime import UTC, datetime

from contracts.messages import ReachOptions
from knowledge import graph
from knowledge.analysis import blind_spots, freshness, strength, traversal
from knowledge.analysis import slice as graph_slice
from knowledge.analysis.records import Edge, FileFacts
from knowledge.structure import TESTS

KIND = "reach"

LIMITATIONS = (
    "As sementes são arquivos: símbolo, contrato e diff ainda não são sementes.",
    "Esta travessia não diz pontos de entrada, capacidades nem sinais de atenção: quem os calcula são outras operações do mapa (entryReach, pelo fecho por arquivo e sem relação de chamada, e attention). Testes por histórico não são calculados.",
    "A força (strong, probable, possible) vem da menor classe de confiança do caminho; não é probabilidade.",
    "Os tetos por salto e total cortam primeiro os de menor força, com vagas guardadas para testes; cut diz quantos arquivos a travessia viu e não mostrou.",
)
IN, OUT = "in", "out"


def reach(index_root: str, project_id: str, seeds: Sequence[str], options: ReachOptions, root: str = "") -> dict:
    """
    Quem depende de ``seeds`` (arquivos do projeto), ou de quem eles dependem (``options.direction``), até ``options.depth`` saltos. Com ``root`` (a pasta do projeto no disco) a resposta confere cada
    relação com o arquivo de hoje e lista em ``stale.files`` os que mudaram depois da indexação; sem ele nada é lido do disco.

    A travessia (o que só depende do índice) sai de ``Slice.results`` quando o índice já a guardou para este pedido; ``stale``, os pontos cegos que dele nascem
    e a hora são refeitos a cada pergunta. As sementes são normalizadas (sem repetição, em ordem de caminho), porque a ordem delas nunca muda o resultado
    e a chave do cache não pode depender dela.
    """
    wanted = sorted(dict.fromkeys(seeds))
    with graph_slice.open_slice(index_root, project_id) as found:
        if found is None:
            # Sem índice nada foi procurado, e a resposta diz isso pelos mesmos campos de sempre.
            missing = tuple(FileFacts(path, graph.NOT_INDEXED) for path in wanted)
            nothing = traversal.Walk((), traversal.Cut())
            walked = _shape(None, missing, nothing, None if options.direction == IN else nothing, blind_spots.Observed(seeds=missing, outbound=options.direction != IN))
            return _answer(walked, options, (), bool(root))
        shape = found.results.cached(KIND, _question(wanted, options), lambda: _traverse(found, wanted, options))
        stale = freshness.stale_files(root, shape["spans"]) if root else ()
        return _answer(shape, options, stale, bool(root))


def _question(seeds: Sequence[str], options: ReachOptions) -> dict:
    """O pedido que identifica a travessia no cache: tudo o que muda o resultado e nada que dependa do disco (a pasta do projeto fica de fora)."""
    return {
        "seeds": list(seeds), "depth": options.depth, "kinds": sorted(options.kinds), "minConfidence": options.min_confidence,
        "maxPerDepth": options.max_per_depth, "maxTotal": options.max_total, "direction": options.direction,
        # A regra do corte entra na chave: um resultado guardado com outra regra não volta depois de o motor ser atualizado.
        "testShare": traversal.TEST_SHARE,
    }


def _traverse(found: graph_slice.Slice, seeds: list[str], options: ReachOptions) -> dict:
    seed_facts = found.facts(seeds)
    nothing = traversal.Walk((), traversal.Cut())
    inward = _walk(found.incoming, traversal.source_of, seeds, options) if options.direction != OUT else nothing
    outward = _walk(found.outgoing, traversal.target_of, seeds, options) if options.direction != IN else None
    reached = (*inward.reached, *(outward.reached if outward else ()))
    reached_facts = found.facts([item.file for item in reached])
    dropped_files, dropped_edges = found.dropped()
    observed = blind_spots.Observed(
        seeds=tuple(seed_facts.values()), reached=tuple(reached_facts.values()), dependents_cut=found.cut,
        unmapped=tuple(sorted(found.unmapped_languages().items(), key=lambda item: (-item[1], item[0]))),
        dropped_files=dropped_files, dropped_edges=dropped_edges,
        ambiguous=sum(1 for item in reached if item.strength == strength.POSSIBLE), outbound=outward is not None,
    )
    return _shape(found.revision, tuple(seed_facts.values()), inward, outward, observed)


def _walk(neighbors: Callable[[str], Sequence[Edge]], far: Callable[[Edge], str], seeds: list[str], options: ReachOptions) -> traversal.Walk:
    return traversal.walk(
        seeds, neighbors, far=far, depth=options.depth, kinds=options.kinds, floor=options.min_confidence or None,
        max_per_depth=options.max_per_depth, max_total=options.max_total,
    )


def _shape(revision: int | None, seeds: tuple[FileFacts, ...], walked: traversal.Walk, outward: traversal.Walk | None, observed: blind_spots.Observed) -> dict:
    """A parte da resposta que só depende do índice, em JSON: é o que o cache guarda. ``spans`` é o que conferir no disco para o ``stale`` de cada pergunta."""
    shape = {
        "graphRevision": revision,
        "seeds": [{"file": item.path, "state": item.state} for item in seeds],
        "affected": [_affected(item) for item in walked.reached],
        "tests": [_test(item) for item in walked.reached if item.kind == TESTS],
        "cut": _cut(walked.cut),
        "blindSpots": [_spot(spot) for spot in blind_spots.from_graph(observed)],
        "spans": freshness.spans_of(edge for item in (*walked.reached, *(outward.reached if outward else ())) for edge in item.hops),
    }
    if outward is not None:
        shape["dependencies"] = [_affected(item) for item in outward.reached]
        shape["dependenciesCut"] = _cut(outward.cut)
    return shape


def _cut(cut: traversal.Cut) -> dict:
    return {"byDepth": [{"depth": depth, "omitted": count} for depth, count in cut.by_depth], "byTotal": cut.by_total, "omitted": cut.omitted}


def _answer(shape: dict, options: ReachOptions, stale: tuple[str, ...], disk_checked: bool) -> dict:
    answer = {
        "graphRevision": shape["graphRevision"],
        "generatedAt": datetime.now(UTC).isoformat(timespec="seconds").replace("+00:00", "Z"),
        "depth": options.depth,
        "seeds": shape["seeds"],
        "affected": shape["affected"],
        "tests": shape["tests"],
        "cut": shape["cut"],
        "blindSpots": [*shape["blindSpots"], *(_spot(spot) for spot in blind_spots.from_disk(stale, disk_checked))],
        "stale": {"checked": disk_checked, "files": list(stale)},
        "limitations": list(LIMITATIONS),
    }
    if "dependencies" in shape:
        answer.update(direction=options.direction, dependencies=shape["dependencies"], dependenciesCut=shape["dependenciesCut"])
    return answer


def _spot(spot: blind_spots.BlindSpot) -> dict:
    return {"kind": spot.kind, "detail": spot.detail, "where": spot.where}


def _affected(item: traversal.Reached) -> dict:
    found = {
        "file": item.file,
        "distance": item.distance,
        "strength": item.strength,
        "pathConfidence": item.path_confidence,
        "kind": item.kind,
        "path": list(item.path),
        "evidence": [
            {"file": edge.evidence.file, "startLine": edge.evidence.start_line, "endLine": edge.evidence.end_line}
            for edge in item.hops if edge.evidence is not None
        ],
    }
    if item.strength == strength.POSSIBLE:
        found["candidates"] = list(item.candidates)
        found["candidatesTotal"] = item.candidates_total
    return found


def _test(item: traversal.Reached) -> dict:
    return {"file": item.file, "reason": "direct" if item.distance == 1 else "transitive", "strength": item.strength}
