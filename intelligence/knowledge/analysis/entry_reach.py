"""Quais pontos de entrada alcançam um arquivo: o fecho lido ao contrário.

O fecho de um ponto de entrada (``closure``) é o arquivo da tela e tudo de que ele depende. A pergunta daqui é a inversa: dado um arquivo, em quais fechos
ele está, ou seja, quais pontos de entrada o alcançam e qual é a capacidade candidata de cada um. **Não há travessia nova**: a resposta é um recorte do
levantamento que ``capabilities`` guarda por revisão do grafo (os fechos, as faixas e os pontos de entrada). Sem ele guardado, é ele que é refeito.

**O que a resposta não pode esconder.** O fecho é por arquivo, e um caminho que passa por um arquivo de índice de pasta (o que só reexporta os vizinhos)
traz todos os reexportados. Um arquivo do núcleo comum (no fecho de nove em cada dez pontos de entrada, ou mais) é alcançado por quase todos, e isso não
separa capacidade nenhuma: quando a lista dele passaria do teto, a resposta traz a contagem (``reachedBy`` de ``population``) e ``summarized``, sem a lista.
Arquivo que nenhum fecho contém não é "arquivo que nenhuma tela usa": só os pontos de entrada que algum leitor lê têm fecho.

Todo número é contagem inteira e toda classe é de vocabulário fechado: não há probabilidade, nota nem percentual.
"""

from __future__ import annotations

from collections import Counter
from collections.abc import Iterable, Sequence

from contracts.messages import ENTRY_REACH_DEFAULT_LIMIT
from knowledge import graph
from knowledge.analysis import blind_spots, capabilities, freshness, strength
from knowledge.analysis import slice as graph_slice
from knowledge.analysis.records import FileFacts

SCHEMA = "ai.knowledge.entryreach.v1"

COMMON_CORE = "common_core"
REEXPORT_INFLATION = "reexport_inflation"
UNREACHED = "unreached_files"

_REEXPORT = (
    "Um caminho que passa por um arquivo de índice de pasta (o que só reexporta os vizinhos) traz todos os arquivos reexportados: o número de pontos de entrada "
    "que alcançam um arquivo pode estar inflado, porque o mapa não segue o nome importado através do índice."
)
_NOT_INDEXED = "O projeto ainda não foi indexado: nada foi lido."

LIMITATIONS = (
    "Um ponto de entrada alcança um arquivo quando o arquivo está no fecho dele: o arquivo da tela (ou o que declara o ponto de entrada) depende dele, direta ou indiretamente, por importação ou uso do nome.",
    "É alcance por arquivo, não por chamada: estar no fecho não prova que a tela executa o arquivo, e mudar o arquivo não prova que a tela muda.",
    "reachedBy conta os pontos de entrada que viraram capacidade candidata (redirecionamento não tem fecho); band diz se o arquivo é exclusivo de um, partilhado ou do núcleo comum. São contagens, não probabilidade.",
    "Arquivo do núcleo comum cuja lista passaria do teto sai resumido (summarized): a contagem vem, a lista não. Nos outros, o teto corta os pontos de entrada mais distantes e cut diz quantos.",
    "declares é quantos pontos de entrada com capacidade o arquivo declara: um arquivo de rotas declara as telas sem estar no fecho delas.",
    "Toda capacidade é candidata e derivada do índice: ninguém a aprovou, e esta resposta não aprova.",
    "stale confere a declaração dos pontos de entrada listados; o caminho do ponto de entrada até o arquivo não é conferido com o disco.",
)


def entry_reach(index_root: str, project_id: str, files: Sequence[str], limit: int = ENTRY_REACH_DEFAULT_LIMIT, root: str = "") -> dict:
    """
    Para cada arquivo de ``files``, os pontos de entrada cujo fecho o contém (até ``limit`` por arquivo, do mais perto ao mais longe) e a capacidade
    candidata de cada um. Sem índice, a mesma forma com o ponto cego ``not_indexed``. Com ``root`` (a pasta do projeto) confere com o arquivo de hoje a
    declaração dos pontos de entrada listados.
    """
    asked = list(dict.fromkeys(files))
    with graph_slice.open_slice(index_root, project_id) as found:
        if found is None:
            listed = [_file(path, graph.NOT_INDEXED, 0, 0, None, [], limit) for path in asked]
            spots = [blind_spots.BlindSpot(blind_spots.NOT_INDEXED, _NOT_INDEXED), blind_spots.BlindSpot(REEXPORT_INFLATION, _REEXPORT), *blind_spots.from_disk((), False)]
            return _shape(None, 0, 0, listed, [], limit, [_spot(spot) for spot in spots], (), False)
        survey = capabilities.surveyed(found)
        facts = found.facts(asked)
    population = len(survey["items"])
    position = {file: at for at, file in enumerate(survey["files"])}
    declares = Counter(item["entryPoint"]["file"] for item in survey["items"])
    owners = {path: survey["owners"][position[path]] if path in position else 0 for path in asked}
    bands = {path: capabilities.band_of(count, population) if count else None for path, count in owners.items()}
    summarized = {path for path in asked if bands[path] == capabilities.CORE and owners[path] > limit}
    reaching = _reaching(survey, {position[path] for path in asked if owners[path] and path not in summarized})
    listed, cited = [], {}
    for path in asked:
        entries = sorted(reaching.get(position.get(path, -1), ()), key=lambda found: (found[1], strength.order(found[2]), found[0]))
        for capability, _, _, item in entries[:limit]:
            cited.setdefault(capability, item)
        listed.append(_file(path, facts[path].state, declares.get(path, 0), owners[path], bands[path], entries, limit, path in summarized))
    capability_items = [item for _, item in sorted(cited.items())]
    stale = freshness.stale_files(root, capabilities.merged(capabilities.declarations(survey, capability_items))) if root else ()
    spots = [*survey["blindSpots"], *(_spot(spot) for spot in (*_observed(listed, population, capabilities.core_at(population)), *_not_indexed(facts.values()), *blind_spots.from_disk(stale, bool(root))))]
    return _shape(
        survey["graphRevision"], population, capabilities.core_at(population), listed, [capabilities.summary(survey, item) for item in capability_items], limit, spots, stale, bool(root),
    )


def _reaching(survey: dict, wanted: set[int]) -> dict[int, list[tuple[str, int, str, dict]]]:
    """
    Para cada arquivo pedido (pela posição na tabela do levantamento), os pontos de entrada cujo fecho o contém: o id da capacidade, o salto desde a origem,
    a força do caminho e o item do levantamento. Pontos de entrada com a mesma origem dividem o fecho, então cada um entra com o mesmo salto.
    """
    found: dict[int, list[tuple[str, int, str, dict]]] = {at: [] for at in wanted}
    if not wanted:
        return found
    sharing: dict[int, list[dict]] = {}
    for item in survey["items"]:
        sharing.setdefault(item["closure"], []).append(item)
    for number, stored in enumerate(survey["closures"]):
        hits = [place for place, member in enumerate(stored["members"]) if member in wanted]
        if not hits:
            continue
        distances = capabilities.distances_of(stored)
        weak = dict(stored["weak"])
        for place in hits:
            path_strength = capabilities.strength_of(weak.get(place, 0))
            found[stored["members"][place]].extend(("capability:" + item["entryPoint"]["id"], distances[place], path_strength, item) for item in sharing.get(number, ()))
    return found


def _file(path: str, state: str, declares: int, reached_by: int, band: str | None, entries: Sequence[tuple[str, int, str, dict]], limit: int, summarized: bool = False) -> dict:
    kept = [] if summarized else entries[:limit]
    return {
        "file": path,
        "state": state,
        "declares": declares,
        "reachedBy": reached_by,
        "band": band,
        "summarized": summarized,
        "entryPoints": [{"capability": capability, "distance": distance, "strength": path_strength} for capability, distance, path_strength, _ in kept],
        "cut": {"omitted": reached_by - len(kept), "limit": limit},
    }


def _observed(listed: Sequence[dict], population: int, core_at: int) -> list[blind_spots.BlindSpot]:
    spots = [blind_spots.BlindSpot(REEXPORT_INFLATION, _REEXPORT)]
    core = [found["file"] for found in listed if found["band"] == capabilities.CORE]
    if core:
        spots.append(blind_spots.BlindSpot(
            COMMON_CORE,
            f"{len(core)} arquivo(s) pedido(s) no núcleo comum, ou seja, no fecho de {core_at} ou mais dos {population} pontos de entrada. Para eles o fecho por arquivo não separa "
            "as capacidades: quase toda tela os alcança, e isso não diz qual delas muda de comportamento se o arquivo mudar.",
        ))
    unreached = [found["file"] for found in listed if not found["reachedBy"]]
    if unreached:
        spots.append(blind_spots.BlindSpot(
            UNREACHED,
            f"{len(unreached)} arquivo(s) pedido(s) fora do fecho de todo ponto de entrada. Isso não prova que nenhuma tela, rota ou endpoint os usa: só têm fecho os pontos de entrada "
            "que algum leitor lê, o fecho não segue relação quebrada nem chave ambígua, e um fecho cortado pelo teto deixa arquivos de fora.",
        ))
    return spots


def _not_indexed(facts: Iterable[FileFacts]) -> list[blind_spots.BlindSpot]:
    """Um ponto cego por arquivo pedido que o índice não tem, com a frase de ``blind_spots``: para ele nada foi procurado, e zero não é resposta."""
    missing = tuple(found for found in facts if found.state == graph.NOT_INDEXED)
    return [spot for spot in blind_spots.from_graph(blind_spots.Observed(seeds=missing)) if spot.kind in (blind_spots.NOT_INDEXED, blind_spots.MORE)]


def _spot(spot: blind_spots.BlindSpot) -> dict:
    return {"kind": spot.kind, "detail": spot.detail, "where": spot.where}


def _shape(revision: int | None, population: int, core_at: int, listed: list[dict], cited: list[dict], limit: int, spots: list[dict], stale: tuple[str, ...], checked: bool) -> dict:
    return {
        "schema": SCHEMA,
        "graphRevision": revision,
        "population": population,
        "coreAt": core_at,
        "files": listed,
        "capabilities": cited,
        "counts": {
            "asked": len(listed),
            "reached": sum(1 for found in listed if found["reachedBy"]),
            "unreached": sum(1 for found in listed if not found["reachedBy"]),
            "summarized": sum(1 for found in listed if found["summarized"]),
            "listsCut": sum(1 for found in listed if found["cut"]["omitted"] and not found["summarized"]),
        },
        "cut": {"omitted": sum(found["cut"]["omitted"] for found in listed), "limit": limit},
        "blindSpots": spots,
        "stale": {"checked": checked, "files": list(stale)},
        "limitations": list(LIMITATIONS),
    }
