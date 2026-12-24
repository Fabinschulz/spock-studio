"""Os pontos de entrada do projeto, lidos do índice: as telas, as rotas e os endpoints que o código declara, com o lugar de cada um.

O índice guarda, por arquivo, o que ``knowledge.surface.read`` tirou dele (``knowledge.surface_rows``); aqui roda a segunda fase da mesma leitura
(``knowledge.surface.linked``), que resolve cada caminho com as constantes de todos os arquivos. É o mesmo código que a avaliação do sistema usa
quando lê os arquivos juntos, então a lista daqui e a de lá só diferem pelo que o índice tem a menos (arquivo fora das fontes, texto cortado no teto).

A resposta segue o envelope das outras análises (``graphRevision``, ``cut``, ``blindSpots``, ``stale``, ``limitations``) e cada item traz a
evidência da aresta ``exposes`` (arquivo e linhas, nunca o trecho). **Projeto sem item não quer dizer projeto sem ponto de entrada**: o que nenhum
leitor de hoje lê é dito em ``blindSpots``, sempre.

A resolução roda a cada pergunta, sem guardar o resultado: ela só lê as linhas ``surface:`` do índice (uma por arquivo que declara rota ou constante
de texto) e a lista de arquivos, e não percorre aresta nenhuma.

A rota por arquivo (Next.js) não tem nó nem aresta ``exposes``: ela vem do caminho do arquivo e do ``next.config`` do projeto, que nenhum arquivo
sozinho conhece. Sai com a classe ``inferred`` e com o próprio arquivo como evidência.
"""

from __future__ import annotations

import posixpath
import re
from collections import Counter
from collections.abc import Sequence
from dataclasses import dataclass

from contracts.messages import ENTRY_POINTS_DEFAULT_LIMIT
from knowledge import graph, graph_rows, surface
from knowledge.analysis import blind_spots, freshness
from knowledge.analysis import slice as graph_slice
from knowledge.analysis.records import Evidence
from knowledge.extract import entry_points as layer

SCHEMA = "ai.knowledge.entrypoints.v1"
# O que ``knowledge.surface`` lê hoje. Um leitor novo entra aqui e sai da lista fixa de pontos cegos no mesmo passo.
READERS = (
    surface.REACT_ROUTER, surface.ASPNET_MINIMAL, surface.ASPNET_CONTROLLER, surface.NEXT_APP, surface.NEXT_PAGES,
    surface.FLUTTER_NAVIGATOR, surface.GO_ROUTER, surface.GETX, surface.AUTO_ROUTE,
)

READERS_ONLY = "readers_only"
FILE_ROUTES = "file_routes"
CONVENTION_ROUTES = "convention_routes"
BACKGROUND_ENTRIES = "background_entries"
LANGUAGE_WITHOUT_READER = "language_without_reader"
FRAMEWORK_WITHOUT_READER = "framework_without_reader"
UNRESOLVED_PATHS = "unresolved_paths"
PARTIAL_PATHS = "partial_paths"
PENDING_EXTRACTION = "pending_extraction"
DECLARATIONS_CUT = "declarations_cut"
CONSTANTS_CUT = "constants_cut"
UNREAD_FILE_ROUTES = "unread_file_routes"
UNCONFIRMED_FILE_ROUTES = "unconfirmed_file_routes"
FLUTTER_ROUTES = "flutter_routes"

_FIXED = (
    (READERS_ONLY, "Só são lidas as rotas de React Router (em objeto e em <Route>), os endpoints de ASP.NET (Minimal API e controllers com atributo), as rotas por "
                   "arquivo do Next.js (app e pages) e as rotas do Flutter (rotas nomeadas, go_router, GetX e auto_route). O que outro framework declara não está na lista, "
                   "e lista vazia não quer dizer projeto sem ponto de entrada."),
    (FILE_ROUTES, "Rota por arquivo só é lida no Next.js, e só debaixo de uma pasta com next.config: a de Remix, Nuxt, SvelteKit e Expo Router não é lida. No Next.js "
                  "ficam de fora o middleware (ou proxy), as Server Actions, os arquivos de metadados (sitemap, robots, imagens) e o que rewrites, redirects, basePath, "
                  "pageExtensions e i18n do next.config mudam."),
    (CONVENTION_ROUTES, "Rota registrada por convenção ou por reflexão (rota convencional de controller, varredura de assembly, tabela montada em tempo de execução) não é lida: ela não está escrita onde o leitor olha."),
    (BACKGROUND_ENTRIES, "Job agendado, consumidor de fila, handler de evento e comando de terminal também são pontos de entrada e não são lidos."),
)
_NOT_INDEXED = "O projeto ainda não foi indexado: nada foi lido."
_FLUTTER = ("No Flutter só são lidas as rotas com caminho escrito: a tabela routes e o home do aplicativo, o onGenerateRoute que compara settings.name, GoRoute (go_router), "
            "GetPage (GetX) e a lista de rotas do auto_route. Tela aberta por Navigator.push com rota sem nome, o caminho que o auto_route gera para a rota sem path "
            "(sai como não resolvida) e o redirecionamento do initial dele, Flutter Modular e Beamer não são lidos.")

LIMITATIONS = (
    "Cada item é uma declaração escrita no código (extracted) ou, na rota por arquivo, o lugar do arquivo na pasta de rotas (inferred): a lista não diz se a rota está ativa, protegida ou alcançável em execução.",
    "Caminho montado em tempo de execução sai com resolved falso e a expressão como foi escrita; nada é adivinhado.",
    "Uma constante vale pelo nome no projeto inteiro: o mesmo nome com valores diferentes em arquivos diferentes não resolve, e constante com espaço ou muito longa não é guardada.",
    "Arquivo de teste e arquivo acima do teto de leitura não são lidos.",
    "stale confere o trecho de cada declaração contra o disco; o arquivo que define a constante de um caminho não é conferido.",
    "Rota por arquivo é deduzida do caminho do arquivo (inferred), não tem nó no grafo e stale não a confere: o arquivo pode ter saído do disco depois da indexação.",
)

# Linguagens que o índice conhece e que não declaram ponto de entrada: listá-las como "sem leitor" esconderia as que importam.
_NEVER_AN_ENTRY = frozenset({"css", "scss", "sql"})

# O arquivo de configuração que denuncia um framework sem leitor. Só o nome do arquivo: nada é aberto para adivinhar versão ou modo de rota.
_FRAMEWORK_SIGNS = (
    (re.compile(r"^remix\.config\.(?:js|cjs|mjs|ts)$"), "Remix"),
    (re.compile(r"^nuxt\.config\.(?:js|mjs|ts)$"), "Nuxt"),
    (re.compile(r"^svelte\.config\.(?:js|cjs|mjs|ts)$"), "SvelteKit"),
    (re.compile(r"^astro\.config\.(?:js|cjs|mjs|ts)$"), "Astro"),
    (re.compile(r"^angular\.json$"), "Angular"),
    (re.compile(r"^manage\.py$"), "Django"),
)


def entry_points(index_root: str, project_id: str, paths: tuple[str, ...] = (), limit: int = ENTRY_POINTS_DEFAULT_LIMIT, root: str = "") -> dict:
    """
    Os pontos de entrada do projeto indexado (os de ``paths``, arquivos ou pastas, quando vierem), ou, sem índice, a mesma forma vazia com o
    ponto cego ``not_indexed``. Com ``root`` (a pasta do projeto) confere o trecho de cada declaração com o arquivo de hoje.
    """
    with graph_slice.open_slice(index_root, project_id) as found:
        if found is None:
            spots = [blind_spots.BlindSpot(blind_spots.NOT_INDEXED, _NOT_INDEXED), *_fixed(), *blind_spots.from_disk((), False)]
            return _shape(None, [], _counts([]), {"omitted": 0, "limit": limit}, spots, (), False)
        return _read(found, paths, limit, root)


@dataclass(frozen=True)
class Declared:
    """Os pontos de entrada de um índice aberto, na ordem da resposta, com a chave de cada um, e o que a leitura não enxerga (só o que depende do índice)."""

    listed: tuple[tuple[str, surface.SurfaceItem], ...]
    spots: tuple[blind_spots.BlindSpot, ...]
    files: frozenset[str]


def declared(found: graph_slice.Slice, paths: tuple[str, ...] = ()) -> Declared:
    """A lista inteira, sem teto e sem disco: é o que ``entry_points`` corta e confere, e o que ``capabilities`` compõe com o fecho de cada um."""
    stored = found.surfaces()
    inventory = found.inventory()
    known = frozenset(path for path, _, _, _ in inventory)
    listed = [(key, item) for key, item in surface.linked(stored, set(known)) if within(item.file, paths)]
    listed.sort(key=lambda pair: (pair[1].file, pair[1].line, pair[1].path or "", pair[0]))
    spots = (
        *_fixed(),
        *_languages(inventory),
        *_frameworks(inventory),
        *_observed([item for _, item in listed], stored, found.pending_extraction(sorted(layer.EntryPointExtractor.languages))),
        *_file_routes(set(known)),
        *_flutter(inventory),
    )
    return Declared(tuple(listed), spots, known)


def described(found: graph_slice.Slice, listed: Sequence[tuple[str, surface.SurfaceItem]]) -> tuple[list[dict], list[list]]:
    """Cada ponto de entrada de ``listed`` na forma do contrato, com a evidência da aresta ``exposes``, e o que conferir no disco para eles (``freshness``)."""
    exposed = found.exposed(sorted({item.file for _, item in listed}))
    entries = [_entry(key, item, _by_file(item) if item.framework in surface.BY_FILE else exposed.get((item.file, layer.KEY_PREFIX + key))) for key, item in listed]
    return entries, freshness.spans_of_evidence(evidence for _, evidence in exposed.values() if evidence is not None)


def _read(found: graph_slice.Slice, paths: tuple[str, ...], limit: int, root: str) -> dict:
    known = declared(found, paths)
    kept = known.listed[:limit]
    entries, spans = described(found, kept)
    stale = freshness.stale_files(root, spans) if root else ()
    items = [item for _, item in known.listed]
    spots = [*known.spots, *blind_spots.from_disk(stale, bool(root))]
    return _shape(found.revision, entries, _counts(items), {"omitted": len(known.listed) - len(kept), "limit": limit}, spots, stale, bool(root))


def within(file: str, paths: tuple[str, ...]) -> bool:
    return not paths or any(file == path or file.startswith(path.rstrip("/") + "/") for path in paths)


def _entry(key: str, item: surface.SurfaceItem, edge: tuple[str, Evidence | None] | None) -> dict:
    confidence, evidence = edge or (graph_rows.CONFIDENCE_BY_KIND[layer.EXPOSES], None)
    return {
        "id": graph_rows.declared_id(layer.ENTRY_POINT, item.file, layer.KEY_PREFIX + key),
        "kind": item.kind,
        "framework": item.framework,
        "method": item.method,
        "path": item.path,
        "resolved": item.resolved,
        "expression": item.expression,
        "file": item.file,
        "line": item.line,
        "component": item.component,
        "module": item.module,
        "target": item.target,
        "partial": item.partial,
        "confidence": confidence,
        "evidence": [] if evidence is None else [{"file": evidence.file, "startLine": evidence.start_line, "endLine": evidence.end_line}],
    }


def _by_file(item: surface.SurfaceItem) -> tuple[str, Evidence]:
    """O que a rota por arquivo tem no lugar da aresta: a classe mais fraca (o caminho é deduzido) e o lugar no arquivo, sem trecho a conferir."""
    return graph_rows.INFERRED, Evidence(item.file, item.line, item.line, None)


def _counts(items: list[surface.SurfaceItem]) -> dict:
    return {
        "total": len(items),
        "unresolved": sum(1 for item in items if not item.resolved),
        "partial": sum(1 for item in items if item.partial),
        "files": len({item.file for item in items}),
        "byKind": dict(sorted(Counter(item.kind for item in items).items())),
        "byFramework": dict(sorted(Counter(item.framework for item in items).items())),
    }


def _fixed() -> list[blind_spots.BlindSpot]:
    return [blind_spots.BlindSpot(kind, detail) for kind, detail in _FIXED]


def _languages(inventory: tuple[tuple[str, str, str, int], ...]) -> list[blind_spots.BlindSpot]:
    """Por linguagem de código que nenhum leitor de ponto de entrada lê, quantos arquivos o projeto tem nela."""
    read = layer.EntryPointExtractor.languages
    found: Counter = Counter()
    for path, _, language, _ in inventory:
        name = language if language in graph_slice.CODE_LANGUAGES else graph.unmapped_name(path, language)
        if name and name not in read and name not in _NEVER_AN_ENTRY:
            found[name] += 1
    ordered = sorted(found.items(), key=lambda item: (-item[1], item[0]))
    return _capped(LANGUAGE_WITHOUT_READER, [
        blind_spots.BlindSpot(LANGUAGE_WITHOUT_READER, f"{count} arquivo(s) nesta linguagem: nenhum leitor de ponto de entrada a lê, então o que eles expõem não está na lista.", name)
        for name, count in ordered
    ])


def _frameworks(inventory: tuple[tuple[str, str, str, int], ...]) -> list[blind_spots.BlindSpot]:
    found: list[blind_spots.BlindSpot] = []
    for path, _, _, _ in inventory:
        name = posixpath.basename(path)
        for sign, framework in _FRAMEWORK_SIGNS:
            if sign.match(name):
                found.append(blind_spots.BlindSpot(FRAMEWORK_WITHOUT_READER, f"O projeto tem a configuração de {framework} e não há leitor para os pontos de entrada dele.", path))
    return _capped(FRAMEWORK_WITHOUT_READER, found)


def _observed(items: list[surface.SurfaceItem], stored: list[surface.FileSurface], pending: int) -> list[blind_spots.BlindSpot]:
    spots: list[blind_spots.BlindSpot] = []
    unresolved = sum(1 for item in items if not item.resolved)
    if unresolved:
        spots.append(blind_spots.BlindSpot(UNRESOLVED_PATHS, f"{unresolved} ponto(s) de entrada têm o caminho montado em tempo de execução ou por constante que o índice não resolve: saem com a expressão escrita, sem caminho."))
    partial = sum(1 for item in items if item.partial)
    if partial:
        spots.append(blind_spots.BlindSpot(PARTIAL_PATHS, f"{partial} endpoint(s) têm um prefixo que o leitor não achou (grupo recebido por parâmetro, rota do controller ausente): o caminho mostrado pode estar incompleto."))
    if pending:
        spots.append(blind_spots.BlindSpot(PENDING_EXTRACTION, f"{pending} arquivo(s) ainda não foram relidos pela camada de pontos de entrada (o índice reextrai em lotes): o que eles declaram pode faltar."))
    spots.extend(_capped(DECLARATIONS_CUT, [
        blind_spots.BlindSpot(DECLARATIONS_CUT, f"O arquivo declara mais pontos de entrada do que o teto por arquivo ({layer.MAX_DECLARATIONS}): {file.declarations_cut} ficaram de fora.", file.path)
        for file in stored if file.declarations_cut
    ]))
    spots.extend(_capped(CONSTANTS_CUT, [
        blind_spots.BlindSpot(CONSTANTS_CUT, f"O arquivo define mais constantes de texto do que o teto por arquivo ({layer.MAX_CONSTANTS}): {file.constants_cut} ficaram de fora, e um caminho que as use não resolve.", file.path)
        for file in stored if file.constants_cut
    ]))
    return spots


def _file_routes(known: set[str]) -> list[blind_spots.BlindSpot]:
    """O que existe com cara de rota por arquivo e não está na lista: a rota sem URL própria e a pasta que nenhum next.config confirma."""
    unread = _capped(UNREAD_FILE_ROUTES, [
        blind_spots.BlindSpot(UNREAD_FILE_ROUTES, "Rota paralela (@slot) ou interceptada do Next.js: não tem URL própria e não é lida como ponto de entrada.", path)
        for path in surface.nextjs.unread(known)
    ])
    unconfirmed = _capped(UNCONFIRMED_FILE_ROUTES, [
        blind_spots.BlindSpot(UNCONFIRMED_FILE_ROUTES, "O arquivo tem nome de rota do App Router do Next.js, mas não há next.config na pasta acima de app: não foi lido como rota.", path)
        for path in surface.nextjs.lookalikes(known)
    ])
    return [*unread, *unconfirmed]


def _flutter(inventory: tuple[tuple[str, str, str, int], ...]) -> list[blind_spots.BlindSpot]:
    """O que o leitor de Flutter não lê só interessa a um projeto que tem Dart."""
    return [blind_spots.BlindSpot(FLUTTER_ROUTES, _FLUTTER)] if any(language == "dart" for _, _, language, _ in inventory) else []


def _capped(kind: str, found: list[blind_spots.BlindSpot]) -> list[blind_spots.BlindSpot]:
    """Os primeiros ``MAX_WHERE`` de uma situação; o resto vira uma linha de contagem, como em ``blind_spots``."""
    kept = found[: blind_spots.MAX_WHERE]
    if len(found) > blind_spots.MAX_WHERE:
        kept.append(blind_spots.BlindSpot(blind_spots.MORE, f"Mais {len(found) - blind_spots.MAX_WHERE} na situação '{kind}', sem listar."))
    return kept


def _shape(revision: int | None, entries: list[dict], counts: dict, cut: dict, spots: list[blind_spots.BlindSpot], stale: tuple[str, ...], checked: bool) -> dict:
    return {
        "schema": SCHEMA,
        "graphRevision": revision,
        "entryPoints": entries,
        "counts": counts,
        "readers": list(READERS),
        "cut": cut,
        "blindSpots": [{"kind": spot.kind, "detail": spot.detail, "where": spot.where} for spot in spots],
        "stale": {"checked": checked, "files": list(stale)},
        "limitations": list(LIMITATIONS),
    }
