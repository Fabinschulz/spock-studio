"""As bordas do projeto, lidas do índice: as chamadas HTTP que o código faz para fora, com o verbo, o caminho e o lugar de cada uma.

O índice guarda, por arquivo, o que ``knowledge.external.read`` tirou dele (``knowledge.external_rows``); aqui roda a segunda fase da mesma leitura
(``knowledge.external.linked``), que resolve cada URL com as constantes de texto do projeto (as que o leitor de superfície guarda e as de C#). É o
mesmo código de quando os arquivos são lidos juntos (``knowledge.external.extract``), então a lista daqui e a de lá só diferem pelo que o índice tem
a menos.

Não há operação própria: quem entrega as bordas a um consumidor é ``capabilities``, que as junta ao fecho de cada ponto de entrada. ``external_calls``
existe para a régua (``evaluations.external_calls``) e para quem precisa da lista inteira, no envelope das outras análises.

**Projeto sem item não quer dizer projeto sem borda**: o que o leitor não lê é dito em ``blindSpots``, sempre.
"""

from __future__ import annotations

from collections import Counter
from collections.abc import Sequence
from dataclasses import dataclass

from knowledge import external, graph, graph_rows
from knowledge.analysis import blind_spots, freshness
from knowledge.analysis import slice as graph_slice
from knowledge.analysis.records import Evidence
from knowledge.extract import external_calls as layer

HTTP = "http"
DEFAULT_LIMIT = 500

BOUNDARY_READERS = "boundary_readers_only"
BOUNDARY_CLIENT_SIGN = "boundary_client_sign"
BOUNDARY_SERVER = "boundary_server_unknown"
BOUNDARY_LANGUAGE = "boundary_language_without_reader"
BOUNDARY_UNRESOLVED = "boundary_unresolved_paths"
BOUNDARY_PARTIAL = "boundary_partial_paths"
BOUNDARY_NO_VERB = "boundary_without_verb"
BOUNDARY_PENDING = "boundary_pending_extraction"
BOUNDARY_CUT = "boundary_calls_cut"

_FIXED = (
    (BOUNDARY_READERS, "Só são lidas as chamadas HTTP escritas em TypeScript e JavaScript (fetch, axios e instâncias dele, invólucro com método de nome de verbo), em Dart "
                       "(dio, pacote http, anotações do Retrofit, invólucro com url nomeado ou com path literal) e em C# (HttpClient e HttpRequestMessage). Acesso a dados (DbSet, SQL), "
                       "filas, arquivos, GraphQL, gRPC, WebSocket e chamada remota por nome de operação não são lidos, e lista vazia não quer dizer projeto sem borda."),
    (BOUNDARY_CLIENT_SIGN, "Uma chamada só entra quando algo no arquivo diz que quem a recebe é um cliente HTTP (o nome, o tipo declarado, a criação ou o import). "
                           "Ficam de fora a função de invólucro com nome próprio, o método de invólucro sem nome de verbo que recebe o endereço sem nome, o hook de dados "
                           "(useSWR, React Query), o cliente gerado, o Refit, o RestSharp, "
                           "o HttpClient de dart:io, e a chamada em arquivo de teste ou gerado."),
    (BOUNDARY_SERVER, "O caminho relativo não diz o servidor: o endereço base vem da configuração do cliente ou do ambiente, que não são lidos. "
                      "Duas chamadas com o mesmo caminho podem ir a servidores diferentes."),
)
_NOT_INDEXED = "O projeto ainda não foi indexado: nada foi lido."

LIMITATIONS = (
    "Cada item é uma chamada escrita no código (inferred): que o receptor é um cliente HTTP é dedução do leitor, e a lista não diz se a chamada executa.",
    "O pedaço de execução dentro do caminho sai entre chaves, com o nome escrito; a query não faz parte do caminho.",
    "Caminho sem literal no começo (recebido por parâmetro, devolvido por função) sai com resolved falso e a expressão escrita; nada é adivinhado.",
    "Uma constante vale primeiro no próprio arquivo; a do projeto só vale com nome único e com cara de constante, e as de C# só são guardadas do arquivo que tem chamada.",
    "A mesma chamada escrita mais de uma vez no arquivo é um item só, com a contagem em sites e a evidência do primeiro lugar.",
    "stale confere o trecho de cada chamada listada contra o disco; o arquivo que define a constante de um caminho não é conferido.",
)

# Linguagens de código em que não se espera chamada HTTP escrita: listá-las como "sem leitor" esconderia as que importam.
_NEVER_A_CALLER = frozenset({"css", "scss", "sql"})


@dataclass(frozen=True)
class Declared:
    """As bordas de um índice aberto, na ordem da resposta, com a chave de cada uma, e o que a leitura não enxerga (só o que depende do índice)."""

    listed: tuple[tuple[str, external.ExternalCall], ...]
    spots: tuple[blind_spots.BlindSpot, ...]


def external_calls(index_root: str, project_id: str, paths: tuple[str, ...] = (), limit: int = DEFAULT_LIMIT, root: str = "") -> dict:
    """
    As bordas do projeto indexado (as de ``paths``, arquivos ou pastas, quando vierem), ou, sem índice, a mesma forma vazia com o ponto cego
    ``not_indexed``. Com ``root`` (a pasta do projeto) confere o trecho de cada chamada listada com o arquivo de hoje.
    """
    with graph_slice.open_slice(index_root, project_id) as found:
        if found is None:
            spots = [blind_spots.BlindSpot(blind_spots.NOT_INDEXED, _NOT_INDEXED), *fixed(), *blind_spots.from_disk((), False)]
            return _shape(None, [], counts([]), {"omitted": 0, "limit": limit}, spots, (), False)
        known = declared(found, paths)
        kept = known.listed[:limit]
        entries, spans = described(found, kept)
        stale = freshness.stale_files(root, spans) if root else ()
        spots = [*known.spots, *blind_spots.from_disk(stale, bool(root))]
        return _shape(found.revision, entries, counts([item for _, item in known.listed]), {"omitted": len(known.listed) - len(kept), "limit": limit}, spots, stale, bool(root))


def declared(found: graph_slice.Slice, paths: tuple[str, ...] = ()) -> Declared:
    """A lista inteira, sem teto e sem disco: é o que ``external_calls`` corta e confere, e o que ``capabilities`` junta ao fecho de cada ponto de entrada."""
    stored = found.externals()
    constants: dict[str, dict[str, str | None]] = {file.path: dict(file.constants) for file in found.surfaces()}
    for file in stored:
        constants[file.path] = {**constants.get(file.path, {}), **file.constants}
    listed = [(key, item) for key, item in external.linked(stored, constants) if _within(item.file, paths)]
    listed.sort(key=lambda pair: (pair[1].file, pair[1].line, pair[1].path or "", pair[0]))
    inventory = found.inventory()
    spots = (
        *fixed(),
        *_languages(inventory),
        *_observed([item for _, item in listed], stored, found.pending_extraction(sorted(layer.ExternalCallExtractor.languages))),
    )
    return Declared(tuple(listed), spots)


def described(found: graph_slice.Slice, listed: Sequence[tuple[str, external.ExternalCall]]) -> tuple[list[dict], list[list]]:
    """Cada borda de ``listed`` na forma da resposta, com a evidência da aresta ``calls_external``, e o que conferir no disco para elas (``freshness``)."""
    called = found.called(sorted({item.file for _, item in listed}))
    edges = [called.get((item.file, layer.KEY_PREFIX + key)) for key, item in listed]
    entries = [entry(key, item, edge) for (key, item), edge in zip(listed, edges, strict=True)]
    return entries, freshness.spans_of_evidence(edge[1] for edge in edges if edge is not None and edge[1] is not None)


def entry(key: str, item: external.ExternalCall, edge: tuple[str, Evidence | None] | None) -> dict:
    confidence, evidence = edge or (graph_rows.CONFIDENCE_BY_KIND[layer.CALLS_EXTERNAL], None)
    return {
        "id": graph_rows.declared_id(layer.EXTERNAL_API, item.file, layer.KEY_PREFIX + key),
        "kind": HTTP,
        "method": item.method,
        "called": item.called,
        "host": item.host,
        "path": item.path,
        "resolved": item.resolved,
        "partial": item.partial,
        "base": item.base,
        "parameters": item.parameters,
        "expression": item.expression,
        "file": item.file,
        "line": item.line,
        "sites": item.sites,
        "confidence": confidence,
        "evidence": [] if evidence is None else [{"file": evidence.file, "startLine": evidence.start_line, "endLine": evidence.end_line}],
    }


def counts(items: Sequence[external.ExternalCall]) -> dict:
    return {
        "total": len(items),
        "unresolved": sum(1 for item in items if not item.resolved),
        "partial": sum(1 for item in items if item.partial),
        "withoutVerb": sum(1 for item in items if item.method is None),
        "absolute": sum(1 for item in items if item.host),
        "files": len({item.file for item in items}),
        "byMethod": dict(sorted(Counter(item.method or "unknown" for item in items).items())),
    }


def fixed() -> list[blind_spots.BlindSpot]:
    return [blind_spots.BlindSpot(kind, detail) for kind, detail in _FIXED]


def _within(file: str, paths: tuple[str, ...]) -> bool:
    return not paths or any(file == path or file.startswith(path.rstrip("/") + "/") for path in paths)


def _languages(inventory: tuple[tuple[str, str, str, int], ...]) -> list[blind_spots.BlindSpot]:
    """Por linguagem de código que o leitor de bordas não lê, quantos arquivos o projeto tem nela."""
    read = layer.ExternalCallExtractor.languages
    found: Counter = Counter()
    for path, _, language, _ in inventory:
        name = language if language in graph_slice.CODE_LANGUAGES else graph.unmapped_name(path, language)
        if name and name not in read and name not in _NEVER_A_CALLER:
            found[name] += 1
    ordered = sorted(found.items(), key=lambda item: (-item[1], item[0]))
    return _capped(BOUNDARY_LANGUAGE, [
        blind_spots.BlindSpot(BOUNDARY_LANGUAGE, f"{count} arquivo(s) nesta linguagem: o leitor de bordas não a lê, então o que eles chamam para fora não está na lista.", name)
        for name, count in ordered
    ])


def _observed(items: list[external.ExternalCall], stored: list[external.FileCalls], pending: int) -> list[blind_spots.BlindSpot]:
    spots: list[blind_spots.BlindSpot] = []
    unresolved = sum(1 for item in items if not item.resolved)
    if unresolved:
        spots.append(blind_spots.BlindSpot(BOUNDARY_UNRESOLVED, f"{unresolved} chamada(s) externa(s) têm o caminho recebido de fora, devolvido por função ou por constante que o índice não resolve: saem com a expressão escrita, sem caminho."))
    partial = sum(1 for item in items if item.partial)
    if partial:
        spots.append(blind_spots.BlindSpot(BOUNDARY_PARTIAL, f"{partial} chamada(s) externa(s) continuam um prefixo que só existe em execução: o caminho mostrado pode estar incompleto."))
    verbless = sum(1 for item in items if item.method is None)
    if verbless:
        spots.append(blind_spots.BlindSpot(BOUNDARY_NO_VERB, f"{verbless} chamada(s) externa(s) saem sem verbo: o método chamado não tem nome de verbo e nada no lugar o diz (called traz o nome escrito)."))
    if pending:
        spots.append(blind_spots.BlindSpot(BOUNDARY_PENDING, f"{pending} arquivo(s) ainda não foram relidos pela camada de bordas (o índice reextrai em lotes): o que eles chamam pode faltar."))
    spots.extend(_capped(BOUNDARY_CUT, [
        blind_spots.BlindSpot(BOUNDARY_CUT, f"O arquivo escreve mais chamadas externas distintas do que o teto por arquivo ({layer.MAX_CALLS}): {file.calls_cut} ficaram de fora.", file.path)
        for file in stored if file.calls_cut
    ]))
    return spots


def _capped(kind: str, found: list[blind_spots.BlindSpot]) -> list[blind_spots.BlindSpot]:
    kept = found[: blind_spots.MAX_WHERE]
    if len(found) > blind_spots.MAX_WHERE:
        kept.append(blind_spots.BlindSpot(blind_spots.MORE, f"Mais {len(found) - blind_spots.MAX_WHERE} na situação '{kind}', sem listar."))
    return kept


def _shape(revision: int | None, entries: list[dict], totals: dict, cut: dict, spots: Sequence[blind_spots.BlindSpot], stale: tuple[str, ...], checked: bool) -> dict:
    return {
        "graphRevision": revision,
        "externalCalls": entries,
        "counts": totals,
        "cut": cut,
        "blindSpots": [{"kind": spot.kind, "detail": spot.detail, "where": spot.where} for spot in spots],
        "stale": {"checked": checked, "files": list(stale)},
        "limitations": list(LIMITATIONS),
    }
