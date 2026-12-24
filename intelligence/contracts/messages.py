"""A validação completa por JSON Schema roda nos testes do motor; aqui fica só o que a inteligência precisa recusar antes de
executar. Texto livre do pedido só entra em ``goal``.
"""

from __future__ import annotations

import re
from dataclasses import dataclass, field
from typing import NamedTuple

RUN_ID = re.compile(r"^run-[0-9a-f]{12}$")
EXECUTION_ID = re.compile(r"^ex-[0-9a-f]{12}$")
PROJECT_ID = re.compile(r"^p-[0-9a-f]{12}$")
INTERRUPT_ID = re.compile(r"^int-[0-9a-f]{12}$")
APPROVAL_ID = re.compile(r"^apr-[0-9a-f]{12}$")
_WORKFLOW_ID = re.compile(r"^[a-z]+([.][a-z]+)*$")
_VERSION = re.compile(r"^[0-9]+$")
_STACK = re.compile(r"^[a-z0-9][a-z0-9_-]{0,31}$")
_HASH = re.compile(r"^[0-9a-f]{64}$")
_LIMITS = ("maxIterations", "maxMilliseconds", "maxTokens", "maxCostUsd")
# O maior teto que o motor deixa escolher para um fluxo (ModelBudgets); o schema e os testes conferem os três valores.
MAX_TOKENS = 64000
_BROKER_URL = re.compile(r"^http://127\.0\.0\.1:[0-9]{1,5}/v1/model$")


class ContractError(Exception):
    pass


@dataclass(frozen=True)
class Limits:
    max_iterations: int
    max_milliseconds: int
    max_tokens: int
    max_cost_usd: float


@dataclass(frozen=True)
class StartRequest:
    workflow_id: str
    workflow_version: str
    run_id: str
    execution_id: str
    project_id: str
    goal: str
    impact: bool
    requires_approval: bool
    stacks: list[str]
    knowledge_root: str
    execution_root: str
    sources: list[dict] | None
    limits: Limits
    allowed_actions: list[str] = field(default_factory=list)
    model_allowed: bool = False
    agents_locale: str = "pt-BR"
    # Proxy de modelo do motor. Só existe quando o modelo é permitido, e o token só vale para esta execução.
    broker_url: str = field(default="", repr=False)
    broker_token: str = field(default="", repr=False)
    # Fatos do pacote do ContextEngine: entram no prompt antes dos trechos recuperados, sempre como conteúdo do projeto.
    project_facts: list[dict] = field(default_factory=list)


PREVIEW_SCHEMA = "ai.context.preview.v1"


@dataclass(frozen=True)
class PreviewRequest:
    project_id: str
    goal: str
    stacks: list[str]
    knowledge_root: str
    sources: list[dict]
    project_facts: list[dict] = field(default_factory=list)


SEARCH_SCHEMA = "ai.knowledge.search.v1"
MAX_FILTER_TECHNOLOGIES = 20
TECHNOLOGY_ID = re.compile(r"^[a-z0-9-]{1,40}$")
SEARCH_MAX_QUERY = 300
SEARCH_MAX_LIMIT = 10


@dataclass(frozen=True)
class AreaScope:
    """
    As áreas do índice (``@decision/``, ``@reference/``...) que o motor conhece pelo prefixo do caminho. ``areas`` dá os prefixos de cada
    uma; ``file`` é o que nenhum prefixo reclama e não vai na lista. ``only`` são as áreas em que a busca procura, antes do corte dos
    melhores (vazio: a busca de sempre, sem restrição). Com este campo a resposta traz ainda a contagem de candidatos por área.
    """

    areas: dict[str, tuple[str, ...]]
    only: tuple[str, ...] = ()


# ``reach`` (impacto transitivo, documento 6). A profundidade 3 é o padrão porque a 4 já devolve mais da metade de um projeto médio (documento 11,
# seção 6), e 6 é o teto que a fase 2 mediu em tempo interativo. Os tetos de arquivos existem para um concentrador não devolver milhares de itens: o
# motor corta os de menor força primeiro, com vagas guardadas para testes, e diz quantos cortou.
REACH_DEFAULT_DEPTH = 3
REACH_MAX_DEPTH = 6
REACH_KINDS = ("imports", "uses", "tests")
REACH_FLOORS = ("extracted", "inferred")
REACH_DEFAULT_PER_DEPTH = 100
REACH_DEFAULT_TOTAL = 300
REACH_MAX_PER_DEPTH = 1000
REACH_MAX_TOTAL = 2000
# ``in`` é quem depende das sementes (a resposta de sempre), ``out`` é de quem elas dependem e ``both`` são as duas travessias, cada uma em sua lista.
REACH_DIRECTIONS = ("in", "out", "both")
_REACH_FIELDS = {"depth", "kinds", "minConfidence", "maxPerDepth", "maxTotal", "direction"}

# ``between`` (os caminhos curtos entre dois arquivos). A profundidade padrão é o teto: a busca para assim que acha o destino.
BETWEEN_DEFAULT_SLACK = 1
BETWEEN_MAX_SLACK = 2
BETWEEN_DEFAULT_PATHS = 10
BETWEEN_MAX_PATHS = 50
_BETWEEN_FIELDS = {"direction", "maxDepth", "slack", "maxPaths", "kinds", "minConfidence"}


@dataclass(frozen=True)
class ReachOptions:
    """
    As opções do impacto transitivo: até onde ir (``depth``), por quais relações (``kinds``), a classe mínima de uma aresta atravessada (``min_confidence``,
    vazio para todas) e os tetos de arquivos por salto e no total. Valores fora destes limites o contrato recusa antes de chegar ao índice.
    """

    depth: int = REACH_DEFAULT_DEPTH
    kinds: tuple[str, ...] = REACH_KINDS
    min_confidence: str = ""
    max_per_depth: int = REACH_DEFAULT_PER_DEPTH
    max_total: int = REACH_DEFAULT_TOTAL
    direction: str = "in"


@dataclass(frozen=True)
class BetweenOptions:
    """
    As opções dos caminhos entre dois arquivos: em que sentido procurar (``out``: o primeiro depende do segundo; ``in``: o contrário; ``both``), até quantos saltos,
    quantos saltos a mais que o menor caminho ainda entram (``slack``), quantos caminhos listar, e os tipos e o piso de confiança, como em ``ReachOptions``.
    """

    direction: str = "both"
    max_depth: int = REACH_MAX_DEPTH
    slack: int = BETWEEN_DEFAULT_SLACK
    max_paths: int = BETWEEN_DEFAULT_PATHS
    kinds: tuple[str, ...] = REACH_KINDS
    min_confidence: str = ""


# ``attention`` (sinais que ordenam o que olhar primeiro, documento 6, seção 4). ``top`` limita quantos arquivos a lista traz; o resto vem contado em ``cut``.
# Os nomes dos sinais são os de ``knowledge.analysis.attention``, e o teste do contrato confere os dois.
ATTENTION_DEFAULT_TOP = 30
ATTENTION_MAX_TOP = 200
ATTENTION_MAX_MODULE = 200
ATTENTION_SIGNALS = ("centrality", "cycle", "churn", "cochange", "violation", "untested", "size", "complexity")
_ATTENTION_FIELDS = {"module", "top", "signal"}


@dataclass(frozen=True)
class AttentionOptions:
    """
    O que a lista de atenção traz: de um ``module`` (vazio: o projeto, ou os arquivos de ``graph.paths``), os ``top`` primeiros, e só os que têm o sinal
    ``signal`` (vazio: qualquer um). A centralidade é sempre a do projeto inteiro; o escopo só escolhe o que a resposta mostra.
    """

    module: str = ""
    top: int = ATTENTION_DEFAULT_TOP
    signal: str = ""


# ``boundaries`` (o grafo de módulos, ou o de pastas dentro de um módulo, com a confiança e a evidência de cada ligação e os ciclos; documento 6, seção 5.2). Sem ``under`` as
# unidades são os módulos do índice; com ``under`` são as pastas de primeiro nível abaixo dele (as features de um frontend), mais as pastas de ``also`` (``shared``), cada uma como uma unidade.
BOUNDARIES_DEFAULT_PER_LINK = 10
BOUNDARIES_MAX_PER_LINK = 100
BOUNDARIES_DEFAULT_LINKS = 500
BOUNDARIES_MAX_LINKS = 2000
BOUNDARIES_MAX_FOLDER = 500
BOUNDARIES_MAX_ALSO = 8
_BOUNDARIES_FIELDS = {"under", "also", "maxPerLink", "maxLinks"}


@dataclass(frozen=True)
class BoundariesOptions:
    """``under`` e ``also`` são pastas do projeto, sem barra no fim; ``max_per_link`` limita as arestas de exemplo de cada ligação e ``max_links`` as ligações da resposta."""

    under: str = ""
    also: tuple[str, ...] = ()
    max_per_link: int = BOUNDARIES_DEFAULT_PER_LINK
    max_links: int = BOUNDARIES_DEFAULT_LINKS


# ``revision`` (o estado do índice e o que mudou nas arestas desde uma revisão). ``composition`` (do que cada módulo é feito) não tem opções.
REVISION_DEFAULT_LIMIT = 200
REVISION_MAX_LIMIT = 1000
REVISION_MAX_SINCE = 1_000_000_000
_REVISION_FIELDS = {"since", "limit"}


@dataclass(frozen=True)
class RevisionOptions:
    """``since`` é a revisão de partida da diferença (sem ela só vem o estado); ``limit`` é quantas arestas de cada lista a resposta traz."""

    since: int | None = None
    limit: int = REVISION_DEFAULT_LIMIT


# ``entryPoints`` (as telas, as rotas e os endpoints que o código declara). ``paths``, quando vêm, são os arquivos ou as pastas que declaram.
ENTRY_POINTS_DEFAULT_LIMIT = 500
ENTRY_POINTS_MAX_LIMIT = 2000
_ENTRY_POINTS_FIELDS = {"limit"}


@dataclass(frozen=True)
class EntryPointsOptions:
    """``limit`` é quantos pontos de entrada a resposta traz; o que passa dele é dito em ``cut``."""

    limit: int = ENTRY_POINTS_DEFAULT_LIMIT


# ``capabilities`` (as capacidades candidatas: um ponto de entrada, o fecho dele, as bordas e os testes que tocam o fecho). ``paths``, quando vêm, são os
# arquivos ou as pastas que declaram o ponto de entrada ou de onde o fecho parte. Com ``entryPoint`` (o id de um) a resposta traz só aquela capacidade, com os
# arquivos do fecho (até ``maxFiles``) e os testes.
CAPABILITIES_DEFAULT_LIMIT = 100
CAPABILITIES_MAX_LIMIT = 500
CAPABILITIES_DEFAULT_FILES = 500
CAPABILITIES_MAX_FILES = 2000
CAPABILITIES_MAX_ID = 1000
ENTRY_POINT_ID = re.compile(r"^entry_point:.+#ep:.+$")
_CAPABILITIES_FIELDS = {"limit", "entryPoint", "maxFiles"}


@dataclass(frozen=True)
class CapabilitiesOptions:
    """``limit`` é quantas capacidades a lista traz; ``entry_point`` (vazio: a lista) pede o detalhe de uma, com até ``max_files`` arquivos do fecho."""

    limit: int = CAPABILITIES_DEFAULT_LIMIT
    entry_point: str = ""
    max_files: int = CAPABILITIES_DEFAULT_FILES


# ``entryReach`` (o fecho lido ao contrário: para cada arquivo de ``paths``, os pontos de entrada cujo fecho o contém e a capacidade candidata de cada um).
# ``limit`` é quantos pontos de entrada a resposta lista por arquivo; arquivo do núcleo comum que passaria dele sai resumido, só com a contagem.
ENTRY_REACH_DEFAULT_LIMIT = 10
ENTRY_REACH_MAX_LIMIT = 50
_ENTRY_REACH_FIELDS = {"limit"}


@dataclass(frozen=True)
class EntryReachOptions:
    """``limit`` é quantos pontos de entrada cada arquivo lista; o que passa dele é dito no ``cut`` do arquivo."""

    limit: int = ENTRY_REACH_DEFAULT_LIMIT


@dataclass(frozen=True)
class SearchRequest:
    project_id: str
    query: str
    knowledge_root: str
    limit: int
    technologies: tuple[str, ...] = ()
    # Um arquivo do projeto: a busca devolve os commits que o tocaram, em vez de buscar pelo texto da consulta.
    touching: str = ""
    # Uma pergunta ao mapa estrutural (``op``: neighbors, depends, summary) em vez da busca por texto. ``paths`` são arquivos do projeto.
    graph_op: str = ""
    graph_paths: tuple[str, ...] = ()
    # A pasta do projeto no disco, só para ``neighbors``, ``reach``, ``between``, ``entryPoints``, ``capabilities`` e ``entryReach``: com ela cada relação com evidência diz se o trecho mudou (``stale``).
    graph_root: str = ""
    # As opções de ``reach`` (profundidade, tipos, piso de confiança e tetos); só existe com ``graph_op == "reach"``.
    graph_reach: ReachOptions | None = None
    # As opções de ``between`` (sentido, profundidade, folga, teto de caminhos, tipos e piso); só existe com ``graph_op == "between"``.
    graph_between: BetweenOptions | None = None
    # As opções de ``attention`` (módulo, quantos e que sinal); só existe com ``graph_op == "attention"``.
    graph_attention: AttentionOptions | None = None
    # As opções de ``boundaries`` (pasta-base, pastas extras e tetos); só existe com ``graph_op == "boundaries"``.
    graph_boundaries: BoundariesOptions | None = None
    # As opções de ``revision`` (revisão de partida e teto de arestas); só existe com ``graph_op == "revision"``.
    graph_revision: RevisionOptions | None = None
    # As opções de ``entryPoints`` (teto de itens); só existe com ``graph_op == "entryPoints"``.
    graph_entry_points: EntryPointsOptions | None = None
    # As opções de ``capabilities`` (teto da lista, o ponto de entrada do detalhe e o teto de arquivos); só existe com ``graph_op == "capabilities"``.
    graph_capabilities: CapabilitiesOptions | None = None
    # As opções de ``entryReach`` (teto de pontos de entrada por arquivo); só existe com ``graph_op == "entryReach"``.
    graph_entry_reach: EntryReachOptions | None = None
    # Um arquivo ou pasta do projeto: a busca devolve o que o liga ao resto (o mapa estrutural), em vez de buscar pelo texto da consulta.
    around: str = ""
    # As versões do projeto (tags do git indexadas como ``@release/``) e os commits de cada uma, em vez de buscar pelo texto da consulta.
    # ``release_match`` vazio: as ``limit`` mais recentes; com um número ("1.2", "v1.1.0"): as versões que ele nomeia.
    releases: bool = False
    release_match: str = ""
    release_commits: int = 5
    scope: AreaScope | None = None


RELEASE_MAX_COMMITS = 10
SCOPE_MAX_AREAS = 16
SCOPE_MAX_PREFIXES = 8
SCOPE_AREA_NAME = re.compile(r"^[a-z]{2,20}$")
SCOPE_PREFIX = re.compile(r"^@[a-z-]{1,20}/$")
RELEASE_MATCH = re.compile(r"^[A-Za-z0-9._+-]{0,40}$")
GRAPH_OPS = ("neighbors", "depends", "summary", "snapshot", "series", "language", "definitions", "dependents", "reach", "attention", "boundaries", "between", "cycles", "composition", "revision", "entryPoints", "capabilities", "entryReach")
# Em ``definitions``, ``paths`` são nomes de código (``Tabela``, ``Loja.Frete.Tabela``), não caminhos.
SYMBOL_NAME = re.compile(r"^[^\W\d][\w.]{0,199}$")
# Sem caminhos, ``summary``, ``snapshot``, ``series`` e ``attention`` perguntam pelo projeto inteiro; ``snapshot`` aceita um só (o módulo de que quer os
# arquivos) e ``series`` e ``language`` nenhum.
GRAPH_WHOLE_PROJECT_OPS = ("summary", "snapshot", "series", "language", "attention", "boundaries", "composition", "revision", "entryPoints", "capabilities")
GRAPH_MAX_PATHS = 100


SYNC_SCHEMA = "ai.knowledge.sync.v1"
SYNC_SCOPES = ("files", "activity")
SURFACE_SCHEMA = "ai.surface.scan.v1"
SURFACE_MAX_SOURCES = 10_000
SYNC_MAX_REMOVE = 2000
SYNC_MAX_KEEP = 5000
SYNC_MAX_TOUCHES = 200
# Arestas que um documento do motor aponta para outros (arquivos, ou commits): o tipo é do motor, o alvo é o caminho cru.
LINK_KINDS = ("violates", "changes", "anchors", "includes")


@dataclass(frozen=True)
class SyncRequest:
    project_id: str
    knowledge_root: str
    sources: list[dict]
    # "files": a lista inteira das fontes do projeto (o que não vier nela sai). "activity": só os commits; nada sai sem ser pedido.
    scope: str = "files"
    remove: tuple[str, ...] = ()
    keep: int = 0


@dataclass(frozen=True)
class SurfaceRequest:
    project_id: str
    sources: list[dict]


@dataclass(frozen=True)
class ResumeRequest:
    run_id: str
    execution_id: str
    project_id: str
    interrupt_id: str
    approval_id: str
    approved: bool
    action_ids: list[str]
    execution_root: str


def parse_start(payload: object) -> StartRequest:
    body = _object(payload, "mensagem")
    if body.get("schema") != "ai.workflow.start.v2":
        raise ContractError("schema")
    incoming = _object(body.get("input"), "input")
    context = _object(body.get("context"), "context")
    policy = _object(body.get("policy"), "policy")
    limits = _object(body.get("limits"), "limits")
    if any(not isinstance(limits.get(name), (int, float)) or isinstance(limits.get(name), bool) or limits[name] < 0 for name in _LIMITS):
        raise ContractError("limits")
    if limits["maxTokens"] > MAX_TOKENS:
        raise ContractError("limits")
    goal = _goal(incoming.get("goal"))
    stacks = _stacks(context.get("stacks"))
    sources = context.get("sources")
    if sources is not None:
        sources = _sources(sources)
    actions = policy.get("allowedActions")
    if not isinstance(actions, list) or not isinstance(policy.get("modelAllowed"), bool):
        raise ContractError("policy")
    agents_locale = policy.get("agentsLocale", "pt-BR")
    if agents_locale not in ("pt-BR", "en"):
        raise ContractError("policy")
    broker_url, broker_token = _broker(body.get("broker"), policy["modelAllowed"])
    return StartRequest(
        workflow_id=_match(body, "workflowId", _WORKFLOW_ID),
        workflow_version=_match(body, "workflowVersion", _VERSION),
        run_id=_match(body, "runId", RUN_ID),
        execution_id=_match(body, "executionId", EXECUTION_ID),
        project_id=_match(body, "projectId", PROJECT_ID),
        goal=goal,
        impact=incoming.get("impact") is True,
        requires_approval=incoming.get("requiresApproval") is True,
        stacks=stacks,
        knowledge_root=_text(context.get("knowledgeRoot")),
        execution_root=_text(context.get("executionRoot")),
        sources=sources,
        limits=Limits(int(limits["maxIterations"]), int(limits["maxMilliseconds"]), int(limits["maxTokens"]), float(limits["maxCostUsd"])),
        allowed_actions=[item for item in actions if isinstance(item, str)],
        model_allowed=policy["modelAllowed"],
        agents_locale=agents_locale,
        broker_url=broker_url,
        broker_token=broker_token,
        project_facts=_project_facts(context.get("projectFacts")),
    )


def parse_preview(payload: object) -> PreviewRequest:
    body = _object(payload, "mensagem")
    if body.get("schema") != PREVIEW_SCHEMA:
        raise ContractError("schema")
    context = _object(body.get("context"), "context")
    knowledge_root = _text(context.get("knowledgeRoot"))
    if not knowledge_root:
        raise ContractError("knowledgeRoot")
    return PreviewRequest(
        project_id=_match(body, "projectId", PROJECT_ID),
        goal=_goal(body.get("goal")),
        stacks=_stacks(context.get("stacks")),
        knowledge_root=knowledge_root,
        sources=_sources(context.get("sources")),
        project_facts=_project_facts(context.get("projectFacts")),
    )


def parse_search(payload: object) -> SearchRequest:
    body = _object(payload, "mensagem")
    if body.get("schema") != SEARCH_SCHEMA:
        raise ContractError("schema")
    query, limit, root = body.get("query"), body.get("limit"), _text(body.get("knowledgeRoot"))
    graph = _graph(body.get("graph"))
    if not isinstance(query, str) or not 0 < len(query.strip()) <= SEARCH_MAX_QUERY:
        raise ContractError("query")
    if not isinstance(limit, int) or isinstance(limit, bool) or not 1 <= limit <= SEARCH_MAX_LIMIT:
        raise ContractError("limit")
    if not root:
        raise ContractError("knowledgeRoot")
    touching = body.get("touching", "")
    if not isinstance(touching, str) or len(touching) > 500 or "\\" in touching or ".." in touching.split("/"):
        raise ContractError("touching")
    around = body.get("around", "")
    if not isinstance(around, str) or len(around) > 500 or "\\" in around or ".." in around.split("/"):
        raise ContractError("around")
    releases, release_match, release_commits = _releases(body.get("releases"))
    scope = _scope(body.get("scope"))
    return SearchRequest(
        project_id=_match(body, "projectId", PROJECT_ID),
        query=query.strip(),
        knowledge_root=root,
        limit=limit,
        technologies=_technologies(body.get("filters")),
        touching=touching,
        graph_op=graph.op,
        graph_paths=graph.paths,
        graph_root=graph.root,
        graph_reach=graph.reach,
        graph_between=graph.between,
        graph_attention=graph.attention,
        graph_boundaries=graph.boundaries,
        graph_revision=graph.revision,
        graph_entry_points=graph.entry_points,
        graph_capabilities=graph.capabilities,
        graph_entry_reach=graph.entry_reach,
        around=around,
        releases=releases,
        release_match=release_match,
        release_commits=release_commits,
        scope=scope,
    )


def _scope(value: object) -> AreaScope | None:
    if value is None:
        return None
    if not isinstance(value, dict) or set(value) - {"areas", "only"}:
        raise ContractError("scope")
    areas, only = value.get("areas"), value.get("only", [])
    if not isinstance(areas, dict) or not 0 < len(areas) <= SCOPE_MAX_AREAS:
        raise ContractError("scope.areas")
    parsed: dict[str, tuple[str, ...]] = {}
    for name, prefixes in areas.items():
        if not isinstance(name, str) or SCOPE_AREA_NAME.match(name) is None or name == "file":
            raise ContractError("scope.areas")
        if not isinstance(prefixes, list) or not 0 < len(prefixes) <= SCOPE_MAX_PREFIXES:
            raise ContractError("scope.areas")
        if not all(isinstance(prefix, str) and SCOPE_PREFIX.match(prefix) for prefix in prefixes):
            raise ContractError("scope.areas")
        parsed[name] = tuple(dict.fromkeys(prefixes))
    if not isinstance(only, list) or len(only) > len(parsed) + 1 or not all(isinstance(name, str) for name in only):
        raise ContractError("scope.only")
    if any(name != "file" and name not in parsed for name in only):
        raise ContractError("scope.only")
    return AreaScope(areas=parsed, only=tuple(dict.fromkeys(only)))


def _releases(value: object) -> tuple[bool, str, int]:
    if value is None:
        return False, "", SearchRequest.release_commits
    if not isinstance(value, dict) or set(value) - {"match", "commits"}:
        raise ContractError("releases")
    match, commits = value.get("match", ""), value.get("commits", SearchRequest.release_commits)
    if not isinstance(match, str) or RELEASE_MATCH.match(match) is None:
        raise ContractError("releases.match")
    if not isinstance(commits, int) or isinstance(commits, bool) or not 1 <= commits <= RELEASE_MAX_COMMITS:
        raise ContractError("releases.commits")
    return True, match, commits


def _bounded_int(value: object, low: int, high: int, name: str) -> int:
    if not isinstance(value, int) or isinstance(value, bool) or not low <= value <= high:
        raise ContractError(name)
    return value


def _relations(value: dict, name: str) -> tuple[tuple[str, ...], str]:
    """Os tipos e o piso de confiança que ``reach`` e ``between`` aceitam."""
    kinds = value.get("kinds", list(REACH_KINDS))
    if not isinstance(kinds, list) or not 0 < len(kinds) <= len(REACH_KINDS) or any(kind not in REACH_KINDS for kind in kinds):
        raise ContractError(f"{name}.kinds")
    floor = value.get("minConfidence", "")
    if not isinstance(floor, str) or (floor and floor not in REACH_FLOORS):
        raise ContractError(f"{name}.minConfidence")
    return tuple(dict.fromkeys(kinds)), floor


def _direction(value: object, default: str, name: str) -> str:
    found = value.get("direction", default)
    if found not in REACH_DIRECTIONS:
        raise ContractError(f"{name}.direction")
    return found


def _reach(value: object) -> ReachOptions:
    if not isinstance(value, dict) or set(value) - _REACH_FIELDS:
        raise ContractError("graph.reach")
    kinds, floor = _relations(value, "graph.reach")
    return ReachOptions(
        depth=_bounded_int(value.get("depth", REACH_DEFAULT_DEPTH), 1, REACH_MAX_DEPTH, "graph.reach.depth"),
        kinds=kinds,
        direction=_direction(value, "in", "graph.reach"),
        min_confidence=floor,
        max_per_depth=_bounded_int(value.get("maxPerDepth", REACH_DEFAULT_PER_DEPTH), 1, REACH_MAX_PER_DEPTH, "graph.reach.maxPerDepth"),
        max_total=_bounded_int(value.get("maxTotal", REACH_DEFAULT_TOTAL), 1, REACH_MAX_TOTAL, "graph.reach.maxTotal"),
    )


def _between(value: object, paths: list) -> BetweenOptions:
    if not isinstance(value, dict) or set(value) - _BETWEEN_FIELDS:
        raise ContractError("graph.between")
    if len(paths) != 2 or paths[0] == paths[1]:
        raise ContractError("graph.paths")
    kinds, floor = _relations(value, "graph.between")
    return BetweenOptions(
        direction=_direction(value, "both", "graph.between"),
        max_depth=_bounded_int(value.get("maxDepth", REACH_MAX_DEPTH), 1, REACH_MAX_DEPTH, "graph.between.maxDepth"),
        slack=_bounded_int(value.get("slack", BETWEEN_DEFAULT_SLACK), 0, BETWEEN_MAX_SLACK, "graph.between.slack"),
        max_paths=_bounded_int(value.get("maxPaths", BETWEEN_DEFAULT_PATHS), 1, BETWEEN_MAX_PATHS, "graph.between.maxPaths"),
        kinds=kinds,
        min_confidence=floor,
    )


def _attention(value: object, paths: list) -> AttentionOptions:
    if not isinstance(value, dict) or set(value) - _ATTENTION_FIELDS:
        raise ContractError("graph.attention")
    module, signal = value.get("module", ""), value.get("signal", "")
    if not isinstance(module, str) or len(module) > ATTENTION_MAX_MODULE or (module and paths):
        raise ContractError("graph.attention.module")
    if not isinstance(signal, str) or (signal and signal not in ATTENTION_SIGNALS):
        raise ContractError("graph.attention.signal")
    return AttentionOptions(module=module, top=_bounded_int(value.get("top", ATTENTION_DEFAULT_TOP), 1, ATTENTION_MAX_TOP, "graph.attention.top"), signal=signal)


def _folder(value: object, name: str) -> str:
    if not isinstance(value, str) or not value or len(value) > BOUNDARIES_MAX_FOLDER or "\\" in value or value.startswith("/") or value.endswith("/") or ".." in value.split("/"):
        raise ContractError(name)
    return value


def _boundaries(value: object, paths: list) -> BoundariesOptions:
    if not isinstance(value, dict) or set(value) - _BOUNDARIES_FIELDS or paths:
        raise ContractError("graph.boundaries")
    also = value.get("also", [])
    if not isinstance(also, list) or len(also) > BOUNDARIES_MAX_ALSO or (also and "under" not in value):
        raise ContractError("graph.boundaries.also")
    return BoundariesOptions(
        under=_folder(value["under"], "graph.boundaries.under") if "under" in value else "",
        also=tuple(dict.fromkeys(_folder(folder, "graph.boundaries.also") for folder in also)),
        max_per_link=_bounded_int(value.get("maxPerLink", BOUNDARIES_DEFAULT_PER_LINK), 1, BOUNDARIES_MAX_PER_LINK, "graph.boundaries.maxPerLink"),
        max_links=_bounded_int(value.get("maxLinks", BOUNDARIES_DEFAULT_LINKS), 1, BOUNDARIES_MAX_LINKS, "graph.boundaries.maxLinks"),
    )


class _Graph(NamedTuple):
    """O objeto ``graph`` do pedido, já validado: a operação, os caminhos e as opções da operação que as tem."""

    op: str = ""
    paths: tuple[str, ...] = ()
    root: str = ""
    reach: ReachOptions | None = None
    between: BetweenOptions | None = None
    attention: AttentionOptions | None = None
    boundaries: BoundariesOptions | None = None
    revision: RevisionOptions | None = None
    entry_points: EntryPointsOptions | None = None
    capabilities: CapabilitiesOptions | None = None
    entry_reach: EntryReachOptions | None = None


def _graph(value: object) -> _Graph:
    if value is None:
        return _Graph()
    body = _object(value, "graph")
    root = body.get("root", "")
    if not isinstance(root, str) or len(root) > 1000 or (root and body.get("op") not in ("neighbors", "reach", "between", "entryPoints", "capabilities", "entryReach")):
        raise ContractError("graph.root")
    op, paths = body.get("op"), body.get("paths", [])
    if op not in GRAPH_OPS:
        raise ContractError("graph.op")
    if op != "reach" and "reach" in body:
        raise ContractError("graph.reach")
    if op != "between" and "between" in body:
        raise ContractError("graph.between")
    if op != "attention" and "attention" in body:
        raise ContractError("graph.attention")
    if op != "boundaries" and "boundaries" in body:
        raise ContractError("graph.boundaries")
    if op != "revision" and "revision" in body:
        raise ContractError("graph.revision")
    if op != "entryPoints" and "entryPoints" in body:
        raise ContractError("graph.entryPoints")
    if op != "capabilities" and "capabilities" in body:
        raise ContractError("graph.capabilities")
    if op != "entryReach" and "entryReach" in body:
        raise ContractError("graph.entryReach")
    reach = _reach(body["reach"]) if "reach" in body else ReachOptions() if op == "reach" else None
    if not isinstance(paths, list) or len(paths) > GRAPH_MAX_PATHS or (op not in GRAPH_WHOLE_PROJECT_OPS and not paths):
        raise ContractError("graph.paths")
    attention = _attention(body["attention"], paths) if "attention" in body else AttentionOptions() if op == "attention" else None
    if (op == "snapshot" and len(paths) > 1) or (op in ("series", "language", "boundaries", "composition", "revision") and paths):
        raise ContractError("graph.paths")
    for path in paths:
        if not isinstance(path, str) or not path or len(path) > 500 or "\\" in path or ".." in path.split("/"):
            raise ContractError("graph.paths")
        if op == "definitions" and SYMBOL_NAME.match(path) is None:
            raise ContractError("graph.paths")
    boundaries = _boundaries(body["boundaries"], paths) if "boundaries" in body else BoundariesOptions() if op == "boundaries" else None
    between = _between(body.get("between", {}), paths) if op == "between" else None
    revision = _revision(body.get("revision", {})) if op == "revision" else None
    entry_points = _entry_points(body.get("entryPoints", {})) if op == "entryPoints" else None
    capabilities = _capabilities(body.get("capabilities", {})) if op == "capabilities" else None
    entry_reach = _entry_reach(body.get("entryReach", {})) if op == "entryReach" else None
    return _Graph(op, tuple(dict.fromkeys(paths)), root, reach, between, attention, boundaries, revision, entry_points, capabilities, entry_reach)


def _entry_reach(value: object) -> EntryReachOptions:
    if not isinstance(value, dict) or set(value) - _ENTRY_REACH_FIELDS:
        raise ContractError("graph.entryReach")
    return EntryReachOptions(limit=_bounded_int(value.get("limit", ENTRY_REACH_DEFAULT_LIMIT), 1, ENTRY_REACH_MAX_LIMIT, "graph.entryReach.limit"))


def _entry_points(value: object) -> EntryPointsOptions:
    if not isinstance(value, dict) or set(value) - _ENTRY_POINTS_FIELDS:
        raise ContractError("graph.entryPoints")
    return EntryPointsOptions(limit=_bounded_int(value.get("limit", ENTRY_POINTS_DEFAULT_LIMIT), 1, ENTRY_POINTS_MAX_LIMIT, "graph.entryPoints.limit"))


def _capabilities(value: object) -> CapabilitiesOptions:
    if not isinstance(value, dict) or set(value) - _CAPABILITIES_FIELDS:
        raise ContractError("graph.capabilities")
    wanted = value.get("entryPoint", "")
    if not isinstance(wanted, str) or len(wanted) > CAPABILITIES_MAX_ID or (wanted and ENTRY_POINT_ID.match(wanted) is None):
        raise ContractError("graph.capabilities.entryPoint")
    return CapabilitiesOptions(
        limit=_bounded_int(value.get("limit", CAPABILITIES_DEFAULT_LIMIT), 1, CAPABILITIES_MAX_LIMIT, "graph.capabilities.limit"),
        entry_point=wanted,
        max_files=_bounded_int(value.get("maxFiles", CAPABILITIES_DEFAULT_FILES), 1, CAPABILITIES_MAX_FILES, "graph.capabilities.maxFiles"),
    )


def _revision(value: object) -> RevisionOptions:
    if not isinstance(value, dict) or set(value) - _REVISION_FIELDS:
        raise ContractError("graph.revision")
    since = value.get("since")
    return RevisionOptions(
        since=None if since is None else _bounded_int(since, 0, REVISION_MAX_SINCE, "graph.revision.since"),
        limit=_bounded_int(value.get("limit", REVISION_DEFAULT_LIMIT), 1, REVISION_MAX_LIMIT, "graph.revision.limit"),
    )


def parse_sync(payload: object) -> SyncRequest:
    """``sources`` é a lista inteira das fontes do projeto: o que não vier nela sai do índice. Por isso o campo é obrigatório,
    e um pedido sem ele é recusado em vez de valer como lista vazia."""
    body = _object(payload, "mensagem")
    if body.get("schema") != SYNC_SCHEMA:
        raise ContractError("schema")
    root = _text(body.get("knowledgeRoot"))
    if not root:
        raise ContractError("knowledgeRoot")
    scope = body.get("scope", "files")
    remove = body.get("remove", [])
    keep = body.get("keep", 0)
    if scope not in SYNC_SCOPES:
        raise ContractError("scope")
    if not isinstance(remove, list) or len(remove) > SYNC_MAX_REMOVE or not all(isinstance(item, str) for item in remove):
        raise ContractError("remove")
    if not isinstance(keep, int) or isinstance(keep, bool) or not 0 <= keep <= SYNC_MAX_KEEP:
        raise ContractError("keep")
    if scope == "files" and (remove or keep):
        raise ContractError("scope")
    return SyncRequest(
        project_id=_match(body, "projectId", PROJECT_ID),
        knowledge_root=root,
        sources=_sources(body.get("sources")),
        scope=scope,
        remove=tuple(remove),
        keep=keep,
    )


def parse_surface(payload: object) -> SurfaceRequest:
    """O motor manda o texto dos arquivos que podem declarar rota; nada é lido do disco por aqui."""
    body = _object(payload, "mensagem")
    if body.get("schema") != SURFACE_SCHEMA:
        raise ContractError("schema")
    sources = body.get("sources")
    if not isinstance(sources, list) or len(sources) > SURFACE_MAX_SOURCES:
        raise ContractError("sources")
    for item in sources:
        if not isinstance(item, dict) or not isinstance(item.get("path"), str) or not item["path"] or not isinstance(item.get("text"), str):
            raise ContractError("sources")
    return SurfaceRequest(project_id=_match(body, "projectId", PROJECT_ID), sources=sources)


def _technologies(filters: object) -> tuple[str, ...]:
    """As stacks do projeto, para a busca deixar de fora o que é marcado para outras stacks. Ausente: nada filtrado."""
    if filters is None:
        return ()
    if not isinstance(filters, dict) or set(filters) - {"technologies"}:
        raise ContractError("filters")
    values = filters.get("technologies", [])
    if (
        not isinstance(values, list)
        or len(values) > MAX_FILTER_TECHNOLOGIES
        or not all(isinstance(v, str) and TECHNOLOGY_ID.match(v) for v in values)
    ):
        raise ContractError("filters.technologies")
    return tuple(dict.fromkeys(values))


def parse_resume(payload: object) -> ResumeRequest:
    body = _object(payload, "mensagem")
    if body.get("schema") != "ai.workflow.resume.v2":
        raise ContractError("schema")
    decision = _object(body.get("decision"), "decision")
    context = _object(body.get("context"), "context")
    action_ids = decision.get("actionIds")
    if not isinstance(decision.get("approved"), bool) or not isinstance(action_ids, list):
        raise ContractError("decision")
    return ResumeRequest(
        run_id=_match(body, "runId", RUN_ID),
        execution_id=_match(body, "executionId", EXECUTION_ID),
        project_id=_match(body, "projectId", PROJECT_ID),
        interrupt_id=_match(body, "interruptId", INTERRUPT_ID),
        approval_id=_match(decision, "approvalId", APPROVAL_ID),
        approved=decision["approved"],
        action_ids=[item for item in action_ids if isinstance(item, str)],
        execution_root=_text(context.get("executionRoot")),
    )


def _broker(value: object, model_allowed: bool) -> tuple[str, str]:
    """Com modelo permitido, o proxy é obrigatório e só aceita 127.0.0.1; sem modelo, ele não pode vir."""
    if not model_allowed:
        if value is not None:
            raise ContractError("broker")
        return "", ""
    broker = _object(value, "broker")
    url, token = broker.get("url"), broker.get("token")
    if set(broker) != {"url", "token"} or not isinstance(url, str) or not _BROKER_URL.match(url):
        raise ContractError("broker")
    if not isinstance(token, str) or not 32 <= len(token) <= 128:
        raise ContractError("broker")
    return url, token


def _goal(value: object) -> str:
    if not isinstance(value, str) or not 0 < len(value) <= 4000:
        raise ContractError("goal")
    return value


def _stacks(value: object) -> list[str]:
    if not isinstance(value, list) or len(value) > 8 or any(not isinstance(item, str) or not _STACK.match(item) for item in value):
        raise ContractError("stacks")
    return list(dict.fromkeys(value))


_FACT_ID = re.compile(r"^[A-Za-z0-9._:/#-]{1,120}$")
MAX_PROJECT_FACTS = 12
MAX_FACT_TEXT = 1200


def _project_facts(value: object) -> list[dict]:
    """Ausente vale como vazio; presente e fora do formato, o pedido é recusado em vez de ir ao modelo pela metade."""
    if value is None:
        return []
    if not isinstance(value, list) or len(value) > MAX_PROJECT_FACTS:
        raise ContractError("projectFacts")
    for item in value:
        if (
            not isinstance(item, dict)
            or set(item) != {"id", "text"}
            or not isinstance(item["id"], str)
            or not _FACT_ID.match(item["id"])
            or not isinstance(item["text"], str)
            or not 0 < len(item["text"]) <= MAX_FACT_TEXT
        ):
            raise ContractError("projectFacts")
    return [dict(item) for item in value]


def _sources(value: object) -> list[dict]:
    if not isinstance(value, list) or any(not _source_ok(item) for item in value):
        raise ContractError("sources")
    return value


def _source_ok(item: object) -> bool:
    if not isinstance(item, dict) or not isinstance(item.get("path"), str) or not isinstance(item.get("hash"), str):
        return False
    for name in ("touches", *LINK_KINDS):
        if name in item:
            targets = item[name]
            if (
                not isinstance(targets, list)
                or len(targets) > SYNC_MAX_TOUCHES
                or not all(isinstance(path, str) and 0 < len(path) <= 500 for path in targets)
            ):
                return False
    return bool(_HASH.match(item["hash"])) and ("text" not in item or isinstance(item["text"], str))


def _object(value: object, name: str) -> dict:
    if not isinstance(value, dict):
        raise ContractError(name)
    return value


def _match(body: dict, name: str, pattern: re.Pattern) -> str:
    value = body.get(name)
    if not isinstance(value, str) or not pattern.match(value):
        raise ContractError(name)
    return value


def _text(value: object) -> str:
    return value if isinstance(value, str) else ""
