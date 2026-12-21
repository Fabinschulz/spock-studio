"""O levantamento de atenção: a composição que abre a fatia do projeto, mede ciclos, centralidade e histórico, ordena e monta a resposta da operação ``attention``.

Para a atenção o que ``reach`` é para o impacto. A forma da resposta é o campo ``attention[]`` do documento 6, seção 5 (``file``, ``signals``, ``band`` e
``ruleText`` por arquivo), com os ciclos, os hubs, o corte, as regras e os pontos cegos ao lado. **Nenhum campo é probabilidade ou nota**: a faixa é nomeada
e vem com o texto da regra; os números da resposta são contagens e posições. Ciclo e centralidade são sempre os do projeto inteiro, porque um arquivo é
central em relação ao resto dele; o escopo (módulo, arquivos) só escolhe o que a resposta mostra. Consultar nunca grava dados do projeto: a única gravação é a da resposta no cache de resultados (``knowledge.analysis.cache``).
"""

from __future__ import annotations

from collections.abc import Sequence
from dataclasses import dataclass
from datetime import UTC, datetime

from contracts.messages import AttentionOptions
from knowledge.analysis import attention, blind_spots, centrality, cycles, digraph, history, quality
from knowledge.analysis import slice as graph_slice
from knowledge.analysis.records import ProjectGraph
from knowledge.chunking import is_test_path

KIND = "attention"
FILES_CUT = "files_cut"
NOT_CONVERGED = "not_converged"
NO_HISTORY = "no_history"
BULK_COMMITS = "bulk_commits"
AMBIGUOUS_LEFT_OUT = "ambiguous_left_out"
TESTS_CONVENTION = "tests_convention"
VIOLATIONS_SOURCE = "violations_source"
UNKNOWN_MODULE = "unknown_module"

# Quantos componentes de ciclo e quantos nós de cada um a resposta lista pelo nome: um ciclo de mil arquivos não se lê; o tamanho e o exemplo dizem o que importa.
MAX_CYCLES_LISTED = 10
MAX_CYCLE_NODES = 20

LIMITATIONS = (
    "A atenção ordena o que olhar primeiro; não prevê defeito nem diz que o arquivo está errado. As faixas vêm das regras de rules, sem nota nem probabilidade.",
    "Ciclo e centralidade são do projeto inteiro, e só contam relações estruturais (imports e uses) que o índice afirma; relação ambígua fica de fora.",
    "Um ciclo que passa por uma relação uses depende do nome do tipo que o mapa ligou (classe inferred): o exemplo do grupo mostra o caminho para conferir.",
    "Churn e mudança conjunta vêm dos commits indexados e terminam no commit mais novo do índice, não na data de hoje.",
    "Tamanho e complexidade são contagem aproximada por texto, só em C#, TypeScript, JavaScript e Python, e aparecem como informação: não mudam a faixa.",
    "Dependência desatualizada ou vulnerável e testes por histórico ainda não são sinais desta versão.",
)

_STATIC_SPOTS = (
    quality.APPROXIMATION,
    quality.NO_DEPENDENCY_SIGNAL,
    blind_spots.BlindSpot(TESTS_CONVENTION, "Sem teste direto vem da relação tests, que só existe onde o extrator liga o teste ao arquivo pela convenção de nome: em linguagem ou pasta sem essa convenção, todo arquivo aparece sem teste."),
    blind_spots.BlindSpot(VIOLATIONS_SOURCE, "Violação de arquitetura só aparece para o que a última análise de arquitetura indexada apontou; sem a análise no índice, o sinal não existe."),
)


def attend(index_root: str, project_id: str, paths: Sequence[str], options: AttentionOptions) -> dict:
    """
    Os arquivos de código do projeto, do que mais pede atenção ao que menos, até ``options.top``. Com ``paths`` a resposta traz esses arquivos (mesmo sem
    sinal nenhum); com ``options.module``, os arquivos do módulo; sem nenhum dos dois, o projeto, só com quem tem sinal.

    A resposta inteira só depende do índice (nenhum campo lê o disco), então ``Slice.results`` a guarda por revisão e só a hora é refeita a cada pergunta. A ordem
    dos arquivos pedidos aparece na resposta (``scope.files``), então faz parte da chave: a mesma lista em outra ordem é outra pergunta.
    """
    with graph_slice.open_slice(index_root, project_id) as found:
        if found is None:
            return _stamp(_answer(options, paths, None, _empty_findings(), (blind_spots.BlindSpot(blind_spots.NOT_INDEXED, "O projeto ainda não foi indexado: nada foi analisado."),)))
        return _stamp(found.results.cached(KIND, _question(paths, options), lambda: _measure(found, paths, options)))


def _question(paths: Sequence[str], options: AttentionOptions) -> dict:
    """O pedido que identifica a resposta no cache: o escopo, o recorte e o teto da lista."""
    return {"paths": list(paths), "module": options.module, "top": options.top, "signal": options.signal}


def evidence_of(found: graph_slice.Slice) -> attention.Evidence:
    """Tudo o que as análises medem do projeto inteiro, lido da fatia: é a entrada de ``attention.assess`` e o que a régua de qualidade também precisa."""
    project = found.project()
    structure = digraph.dependencies(project)
    return attention.Evidence(
        project=project,
        structure=structure,
        file_cycles=cycles.find(structure),
        module_cycles=cycles.find(digraph.between_modules(project)),
        centrality=centrality.profile(structure),
        history=history.analyse(found.commits(), [path for path in project.files if not is_test_path(path)]),
        violations=found.violations(), quality=found.metrics(),
    )


def _measure(found: graph_slice.Slice, paths: Sequence[str], options: AttentionOptions) -> dict:
    evidence = evidence_of(found)
    project = evidence.project
    dropped_files, dropped_edges = found.dropped()
    observed = blind_spots.Observed(
        seeds=tuple(found.facts(paths).values()), unmapped=tuple(sorted(found.unmapped_languages().items(), key=lambda item: (-item[1], item[0]))),
        dropped_files=dropped_files, dropped_edges=dropped_edges, languages=project.languages,
    )
    code = [path for path in project.files if not is_test_path(path)]
    spots = (*blind_spots.build(observed), *_spots(evidence), *quality.coverage(code, evidence.quality), *_STATIC_SPOTS, *_unknown_module(project, options))
    return _answer(options, paths, found.revision, _Findings(evidence, attention.assess(evidence), attention.hubs(evidence)), spots)


def _stamp(shape: dict) -> dict:
    """Põe a hora da pergunta logo depois da revisão, onde a resposta sempre a teve."""
    return {"graphRevision": shape["graphRevision"], "generatedAt": datetime.now(UTC).isoformat(timespec="seconds").replace("+00:00", "Z"), **{key: value for key, value in shape.items() if key != "graphRevision"}}


@dataclass(frozen=True)
class _Findings:
    """O que ``attend`` mediu: a evidência, a lista inteira ordenada e os hubs. O recorte pedido é de ``_answer``."""

    evidence: attention.Evidence | None
    ranked: tuple[attention.Attention, ...]
    hubs: attention.Hubs


def _empty_findings() -> _Findings:
    return _Findings(None, (), attention.Hubs(attention.HUB_IN_DEGREE, 0, ()))


def _spots(evidence: attention.Evidence) -> list[blind_spots.BlindSpot]:
    found = []
    project, ranks, past = evidence.project, evidence.centrality.pagerank, evidence.history
    if project.cut:
        found.append(blind_spots.BlindSpot(FILES_CUT, f"O índice tem {project.total_files} arquivos de código e a análise leu os {len(project.files)} primeiros por caminho: ciclo e centralidade ignoram o resto."))
    if not ranks.converged:
        found.append(blind_spots.BlindSpot(NOT_CONVERGED, f"O PageRank parou no teto de {ranks.iterations} iterações sem convergir: a posição dos arquivos centrais é aproximada."))
    if past.commits == 0:
        found.append(blind_spots.BlindSpot(NO_HISTORY, "O índice não tem commits indexados com arquivos de código: churn e mudança conjunta não foram calculados."))
    if past.bulk:
        found.append(blind_spots.BlindSpot(BULK_COMMITS, f"{past.bulk} commit(s) tocaram mais de {history.BULK_FILES} arquivos e ficaram fora do churn e da mudança conjunta."))
    left_out = sum(1 for edge in project.edges if edge.kind in digraph.STRUCTURAL and not digraph.counts(edge))
    if left_out:
        found.append(blind_spots.BlindSpot(AMBIGUOUS_LEFT_OUT, f"{left_out} relação(ões) estrutural(is) ambígua(s) ou quebrada(s) ficaram fora dos ciclos e da centralidade."))
    return found


def _unknown_module(project: ProjectGraph, options: AttentionOptions) -> tuple[blind_spots.BlindSpot, ...]:
    if options.module and options.module not in set(project.modules.values()):
        return (blind_spots.BlindSpot(UNKNOWN_MODULE, "Nenhum arquivo de código do índice pertence a este módulo.", options.module),)
    return ()


def _answer(options: AttentionOptions, paths: Sequence[str], revision: int | None, findings: _Findings, spots: Sequence[blind_spots.BlindSpot]) -> dict:
    selected = _select(findings.ranked, options, paths)
    listed = selected[: options.top]
    evidence = findings.evidence
    return {
        "graphRevision": revision,
        "scope": _scope(options, paths),
        "signal": options.signal or None,
        "attention": [_entry(item) for item in listed],
        "cut": {"total": len(selected), "omitted": len(selected) - len(listed), "filesNotLoaded": evidence.project.cut if evidence else 0},
        "hubs": {
            "threshold": findings.hubs.threshold, "total": findings.hubs.total, "omitted": findings.hubs.total - len(findings.hubs.listed),
            "listed": [{"file": file, "dependents": dependents} for file, dependents in findings.hubs.listed],
        },
        "cycles": _cycles(evidence, options, paths),
        "measured": _measured(evidence),
        "rules": {
            "bands": [{"band": band, "rule": attention.BAND_RULES[band]} for band in reversed(attention.BANDS)],
            "signals": [{"name": name, "rule": attention.SIGNAL_RULES[name]} for name in attention.SIGNALS],
            "informative": {"signals": sorted(attention.INFORMATIVE), "rule": attention.INFORMATIVE_RULE},
        },
        "blindSpots": [{"kind": spot.kind, "detail": spot.detail, "where": spot.where} for spot in spots],
        "limitations": list(LIMITATIONS),
    }


def _select(ranked: tuple[attention.Attention, ...], options: AttentionOptions, paths: Sequence[str]) -> list[attention.Attention]:
    """O recorte pedido, na ordem da atenção: os arquivos pedidos (com sinal ou sem), os do módulo ou os do projeto; e só os com o sinal, se foi pedido."""
    if paths:
        wanted = set(paths)
        chosen = [item for item in ranked if item.file in wanted]
    elif options.module:
        chosen = [item for item in ranked if item.module == options.module and item.signals]
    else:
        chosen = [item for item in ranked if item.signals]
    if options.signal:
        chosen = [item for item in chosen if any(signal.name == options.signal for signal in item.signals)]
    return chosen


def _scope(options: AttentionOptions, paths: Sequence[str]) -> dict:
    if paths:
        return {"kind": "files", "module": None, "files": list(paths)}
    return {"kind": "module", "module": options.module, "files": []} if options.module else {"kind": "project", "module": None, "files": []}


def _entry(item: attention.Attention) -> dict:
    return {
        "file": item.file,
        "module": item.module,
        "band": item.band,
        "signals": [{"name": signal.name, "value": signal.value, "rule": signal.rule} for signal in item.signals],
        "ruleText": item.rule_text,
    }


def _cycles(evidence: attention.Evidence | None, options: AttentionOptions, paths: Sequence[str]) -> dict:
    """Os ciclos do escopo: no projeto, todos; num módulo ou numa lista de arquivos, os que passam por eles (de arquivos, e de módulos pelos módulos deles)."""
    if evidence is None:
        return {"files": _components(cycles.Cycles((), {}), None), "modules": _components(cycles.Cycles((), {}), None)}
    modules = evidence.project.modules
    files = set(paths) if paths else {path for path, module in modules.items() if module == options.module} if options.module else None
    return {
        "files": _components(evidence.file_cycles, files),
        "modules": _components(evidence.module_cycles, None if files is None else {modules[path] for path in files if path in modules}),
    }


def _components(found: cycles.Cycles, within: set[str] | None) -> dict:
    chosen = [component for component in found.components if within is None or within.intersection(component.nodes)]
    listed = chosen[:MAX_CYCLES_LISTED]
    return {
        "total": len(chosen),
        "omitted": len(chosen) - len(listed),
        "components": [
            {"size": component.size, "nodes": list(component.nodes[:MAX_CYCLE_NODES]), "nodesOmitted": max(0, component.size - MAX_CYCLE_NODES), "example": list(component.example)}
            for component in listed
        ],
    }


def _measured(evidence: attention.Evidence | None) -> dict | None:
    """Com o que a análise mediu: o tamanho do grafo, o que o PageRank e o betweenness fizeram e a janela do histórico. ``None`` sem índice."""
    if evidence is None:
        return None
    past = evidence.history
    return {
        "files": len(evidence.project.files),
        "relations": evidence.structure.edge_count,
        "pagerank": {"iterations": evidence.centrality.pagerank.iterations, "converged": evidence.centrality.pagerank.converged},
        "betweenness": {"pivots": evidence.centrality.pivots},
        "history": None if past.commits == 0 else {"since": past.since, "until": past.until, "commits": past.commits, "windowDays": history.WINDOW_DAYS},
    }
