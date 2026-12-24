"""As capacidades candidatas do projeto: para cada ponto de entrada, o fecho dele, as bordas e os testes que tocam o fecho.

Uma capacidade aqui é **derivada e candidata**: sai do índice por regra, ninguém a aprovou e nada desta resposta a aprova (``state`` é sempre
``candidate``). As regras de negócio aprovadas que ancoram no fecho quem junta é o motor, que é o dono do Registro; aqui só há o que o índice sabe.

**De onde o fecho parte.** A aresta ``exposes`` sai do arquivo que declara a rota, e um arquivo de rotas declara muitas telas. A origem é o arquivo da
tela (o ``module`` do ponto de entrada, quando é um arquivo do projeto); sem ele, o arquivo que declara, e ``origin.basis`` diz qual das duas valeu.
Redirecionamento não vira capacidade: ele não renderiza nada.

**O que separa uma capacidade da outra.** Cada arquivo de um fecho cai numa faixa, pelo número de pontos de entrada cujo fecho o contém: ``exclusive``
(só este), ``core`` (nove em cada dez, ou mais: o que quase toda tela puxa) e ``shared`` (o resto). São contagens, nunca nota nem percentual: quanto do
fecho é próprio de uma tela é o que decide se o fecho por arquivo serve para casar capacidades (a medida é de ``evaluations.closures``).

**As bordas** de uma capacidade são as chamadas HTTP externas escritas nos arquivos do fecho (``knowledge.analysis.external_calls``), cada uma com a
faixa do arquivo que a escreve. O fecho é por arquivo, então a chamada que o arquivo escreve e esta tela não usa conta junto. Total zero não quer dizer
capacidade sem borda: o que o leitor de bordas não lê vem em ``blindSpots``, sempre.

O levantamento do projeto inteiro (os fechos, as faixas e os testes) sai de ``Slice.results`` quando o índice já o guardou para a revisão do grafo; a
lista, o detalhe de uma capacidade, ``stale`` e os pontos cegos que nascem do disco são refeitos a cada pergunta a partir dele.
"""

from __future__ import annotations

from collections import Counter
from collections.abc import Iterable, Sequence

from contracts.messages import CapabilitiesOptions
from knowledge import surface
from knowledge.analysis import blind_spots, closure, entry_points, external_calls, freshness, strength
from knowledge.analysis import slice as graph_slice
from knowledge.analysis.records import Edge

SCHEMA = "ai.knowledge.capabilities.v1"
KIND = "capabilities"

CANDIDATE = "candidate"
MODULE = "module"
DECLARING_FILE = "declaring-file"
EXCLUSIVE = "exclusive"
SHARED = "shared"
CORE = "core"
BANDS = (EXCLUSIVE, SHARED, CORE)
# O núcleo comum: o arquivo está no fecho de nove em cada dez pontos de entrada, arredondado para cima.
CORE_PER_TEN = 9

# Quantos pontos de entrada viram capacidade, quantos testes e quantas bordas o detalhe lista e quantos arquivos do núcleo a resposta mostra pelo nome.
MAX_POPULATION = 2000
MAX_TESTS = 200
MAX_BOUNDARIES = 200
MAX_CORE_SAMPLE = 20

FILE_CLOSURE = "file_closure"
BOUNDARIES_BY_FILE = "boundaries_by_file"
BOUNDARIES_UNREACHED = "boundaries_unreached"
REDIRECTS_SKIPPED = "redirects_skipped"
DECLARING_FILE_ORIGIN = "declaring_file_origin"
SHARED_ORIGIN = "shared_origin"
CLOSURE_CUT = "closure_cut"
DEPTH_LIMIT = "depth_limit"
POPULATION_CUT = "population_cut"
ENTRY_POINT_NOT_FOUND = "entry_point_not_found"

_FIXED = (
    (FILE_CLOSURE, "O fecho é por arquivo: importar um arquivo traz tudo o que ele importa, inclusive o que a tela não usa (um arquivo que só reexporta outros leva "
                   "todos juntos). Não existe relação de chamada no mapa, então o fecho pode ser maior do que o que de fato executa."),
    (BOUNDARIES_BY_FILE, "As bordas de uma capacidade são as chamadas externas escritas nos arquivos do fecho: a chamada que um arquivo escreve e esta tela não usa "
                         "conta junto, e a que está atrás de uma relação que o mapa não tem não aparece. Total zero não quer dizer capacidade sem borda."),
)
_NOT_INDEXED = "O projeto ainda não foi indexado: nada foi lido."

LIMITATIONS = (
    "Toda capacidade é candidata e derivada do índice: ninguém a aprovou, e esta resposta não aprova, não renomeia e não agrupa capacidades.",
    "As faixas (exclusive, shared, core) contam em quantos pontos de entrada o arquivo aparece; são contagens, não probabilidade nem medida de migração.",
    "Dois pontos de entrada com a mesma origem têm o mesmo fecho: nenhum arquivo dele é exclusivo de um dos dois, e sharedOrigin diz quantos dividem a origem.",
    "Os testes são os que dependem diretamente de um arquivo do fecho por relação que o índice afirma; teste que só exercita a tela pela interface não aparece.",
    "As regras de negócio do Registro não vêm daqui: quem as junta à capacidade é o motor.",
    "A borda tem a faixa do arquivo que a escreve: uma chamada num arquivo do núcleo comum aparece em quase toda capacidade e não distingue nenhuma.",
    "stale confere a declaração do ponto de entrada e, no detalhe, o trecho de cada relação e de cada borda listada; o resto do fecho não é conferido com o disco.",
)

_STRENGTH_CODES = {strength.PROBABLE: 1, strength.POSSIBLE: 2}
_STRENGTH_NAMES = {code: name for name, code in _STRENGTH_CODES.items()}
# O que muda o levantamento além do índice: se uma destas regras mudar, o resultado guardado com a regra antiga não volta.
# ``boundaries`` sobe quando o que o levantamento guarda das bordas muda de forma.
_QUESTION = {"maxFiles": closure.MAX_FILES, "maxDepth": closure.MAX_DEPTH, "relations": list(closure.RELATIONS), "corePerTen": CORE_PER_TEN, "population": MAX_POPULATION, "boundaries": 1}


def capabilities(index_root: str, project_id: str, paths: tuple[str, ...] = (), options: CapabilitiesOptions | None = None, root: str = "") -> dict:
    """
    As capacidades candidatas do projeto indexado (as de ``paths``, arquivos ou pastas que declaram o ponto de entrada ou de onde o fecho parte, quando vierem), ou,
    com ``options.entry_point``, só aquela, com os arquivos do fecho e os testes. Sem índice, a mesma forma vazia com o ponto cego ``not_indexed``. Com ``root``
    (a pasta do projeto) confere com o arquivo de hoje a declaração de cada ponto de entrada e, no detalhe, o trecho de cada relação.
    """
    asked = options or CapabilitiesOptions()
    with graph_slice.open_slice(index_root, project_id) as found:
        if found is None:
            spots = [blind_spots.BlindSpot(blind_spots.NOT_INDEXED, _NOT_INDEXED), *_fixed(), *external_calls.fixed(), *blind_spots.from_disk((), False)]
            return _shape(None, [], _counts(0, [], 0, []), _overlap([], [], 0), {"omitted": 0, "limit": asked.limit}, [_spot(spot) for spot in spots], (), False)
        survey = surveyed(found)
        if asked.entry_point:
            return _one(found, survey, asked, root)
        return _many(survey, paths, asked, root)


def surveyed(found: graph_slice.Slice) -> dict:
    """O levantamento do projeto, do resultado guardado para a revisão do grafo ou refeito agora. Quem lê o fecho ao contrário (``entry_reach``) parte daqui."""
    return found.results.cached(KIND, _QUESTION, lambda: _survey(found))


def _survey(found: graph_slice.Slice) -> dict:
    """
    O levantamento do projeto inteiro, em JSON compacto: é o que o cache guarda. Os arquivos ficam numa tabela (``files``) e cada fecho os cita pela posição,
    na ordem da travessia, com o arquivo anterior de cada um (``via``) e a força só de quem não é ``strong`` (``weak``). Pontos de entrada com a mesma origem
    dividem um fecho só. As bordas ficam só as dos arquivos que algum fecho alcança, cada uma com a posição do arquivo que a escreve.
    """
    known = entry_points.declared(found)
    entries, spans = entry_points.described(found, known.listed)
    candidates = [entry for entry in entries if entry["kind"] != surface.REDIRECT]
    population = candidates[:MAX_POPULATION]
    walked: dict[str, closure.Closure] = {}
    origins: list[tuple[str, str]] = []
    for entry in population:
        origin, basis = _origin(entry, known.files)
        origins.append((origin, basis))
        if origin not in walked:
            walked[origin] = closure.of(origin, found.outgoing, closure.MAX_FILES)
    files = sorted({member.file for found_closure in walked.values() for member in found_closure.members})
    position = {file: at for at, file in enumerate(files)}
    weight = Counter(origin for origin, _ in origins)
    owners = [0] * len(files)
    for origin, found_closure in walked.items():
        for member in found_closure.members:
            owners[position[member.file]] += weight[origin]
    order = {origin: at for at, origin in enumerate(walked)}
    tests = sorted((test, sorted({position[target] for target in targets if target in position})) for test, targets in found.tested().items())
    tests = [(test, touched) for test, touched in tests if touched]
    reached = found.facts(files)
    dropped_files, dropped_edges = found.dropped()
    observed = blind_spots.Observed(
        reached=tuple(reached.values()),
        unmapped=tuple(sorted(found.unmapped_languages().items(), key=lambda item: (-item[1], item[0]))),
        dropped_files=dropped_files, dropped_edges=dropped_edges,
        ambiguous=len({member.file for found_closure in walked.values() for member in found_closure.members if member.strength == strength.POSSIBLE}),
        outbound=True,
    )
    called = external_calls.declared(found)
    calls, call_spans = external_calls.described(found, called.listed)
    reached_calls = [[position[call["file"]], call] for call in calls if call["file"] in position]
    spots = [
        *_fixed(), *known.spots, *called.spots, *blind_spots.from_graph(observed),
        *_observed(len(entries) - len(candidates), len(candidates) - len(population), origins, walked), *_unreached(len(calls) - len(reached_calls)),
    ]
    return {
        "graphRevision": found.revision,
        "files": files,
        "owners": owners,
        "tests": [test for test, _ in tests],
        "touched": [touched for _, touched in tests],
        "closures": [_stored(found_closure, position) for found_closure in walked.values()],
        "items": [{"entryPoint": entry, "closure": order[origin], "basis": basis} for entry, (origin, basis) in zip(population, origins, strict=True)],
        "declared": len(entries),
        "candidates": len(candidates),
        "blindSpots": [_spot(spot) for spot in spots],
        "spans": spans,
        "boundaries": reached_calls,
        "boundariesDeclared": len(calls),
        "boundarySpans": [span for span in call_spans if span[0] in position],
    }


def _unreached(count: int) -> list[blind_spots.BlindSpot]:
    if not count:
        return []
    return [blind_spots.BlindSpot(BOUNDARIES_UNREACHED, f"{count} chamada(s) externa(s) estão em arquivo que o fecho de nenhum ponto de entrada alcança: não aparecem em capacidade nenhuma.")]


def _origin(entry: dict, known: frozenset[str]) -> tuple[str, str]:
    """De onde o fecho parte: o arquivo da tela quando o leitor o ligou a um arquivo do projeto, senão o arquivo que declara."""
    module = entry["module"]
    return (module, MODULE) if module in known else (entry["file"], DECLARING_FILE)


def _stored(found: closure.Closure, position: dict[str, int]) -> dict:
    members = [position[member.file] for member in found.members]
    return {
        "members": members,
        "via": [-1 if member.via is None else position[member.via] for member in found.members],
        "weak": [[at, _STRENGTH_CODES[member.strength]] for at, member in enumerate(found.members) if member.strength in _STRENGTH_CODES],
        "omitted": found.omitted,
        "depthExhausted": found.depth_exhausted,
    }


def _observed(redirects: int, beyond: int, origins: list[tuple[str, str]], walked: dict[str, closure.Closure]) -> list[blind_spots.BlindSpot]:
    spots: list[blind_spots.BlindSpot] = []
    if redirects:
        spots.append(blind_spots.BlindSpot(REDIRECTS_SKIPPED, f"{redirects} redirecionamento(s) não viraram capacidade: um redirecionamento não renderiza nada e não tem fecho próprio."))
    if beyond:
        spots.append(blind_spots.BlindSpot(POPULATION_CUT, f"O projeto declara mais pontos de entrada do que o teto do levantamento ({MAX_POPULATION}): {beyond} ficaram sem capacidade, e as faixas só contam os que entraram."))
    declaring = sum(1 for _, basis in origins if basis == DECLARING_FILE)
    if declaring:
        spots.append(blind_spots.BlindSpot(DECLARING_FILE_ORIGIN, f"{declaring} capacidade(s) partem do arquivo que declara o ponto de entrada, porque o leitor não ligou a tela ou o handler a um arquivo do projeto: "
                                                                  "os pontos de entrada declarados no mesmo arquivo dividem o fecho."))
    shared = sum(count for count in Counter(origin for origin, _ in origins).values() if count > 1)
    if shared:
        spots.append(blind_spots.BlindSpot(SHARED_ORIGIN, f"{shared} ponto(s) de entrada têm a mesma origem que outro: o fecho deles é igual e nenhum arquivo dele é exclusivo de um só."))
    spots.extend(_capped(CLOSURE_CUT, [
        blind_spots.BlindSpot(CLOSURE_CUT, f"O fecho passou do teto de {closure.MAX_FILES} arquivos: {found.omitted} que a travessia viu ficaram de fora, e o que só se alcança por eles não foi visitado.", origin)
        for origin, found in walked.items() if found.omitted
    ]))
    spots.extend(_capped(DEPTH_LIMIT, [
        blind_spots.BlindSpot(DEPTH_LIMIT, f"A travessia parou no teto de {closure.MAX_DEPTH} saltos ainda achando arquivo: pode haver mais além dele.", origin)
        for origin, found in walked.items() if found.depth_exhausted
    ]))
    return spots


def _capped(kind: str, found: list[blind_spots.BlindSpot]) -> list[blind_spots.BlindSpot]:
    kept = found[: blind_spots.MAX_WHERE]
    if len(found) > blind_spots.MAX_WHERE:
        kept.append(blind_spots.BlindSpot(blind_spots.MORE, f"Mais {len(found) - blind_spots.MAX_WHERE} na situação '{kind}', sem listar."))
    return kept


def _many(survey: dict, paths: tuple[str, ...], asked: CapabilitiesOptions, root: str) -> dict:
    wanted = [item for item in survey["items"] if _wanted(survey, item, paths)]
    kept = wanted[: asked.limit]
    return _answer(survey, wanted, [summary(survey, item) for item in kept], {"omitted": len(wanted) - len(kept), "limit": asked.limit}, declarations(survey, kept), [], root)


def _one(found: graph_slice.Slice, survey: dict, asked: CapabilitiesOptions, root: str) -> dict:
    item = next((item for item in survey["items"] if item["entryPoint"]["id"] == asked.entry_point), None)
    cut = {"omitted": 0, "limit": asked.limit}
    if item is None:
        missing = {"kind": ENTRY_POINT_NOT_FOUND, "detail": "O índice não tem capacidade para este ponto de entrada: o id não existe nesta revisão, é de um redirecionamento ou ficou além do teto do levantamento.", "where": asked.entry_point[:500]}
        return _answer(survey, [], [], cut, [], [missing], root)
    detail, spans = _detail(found, survey, item, asked.max_files)
    called = {boundary["file"] for boundary in detail["boundaries"]}
    spans = [*spans, *(span for span in survey["boundarySpans"] if span[0] in called)]
    return _answer(survey, [item], [{**summary(survey, item), "detail": detail}], cut, [*declarations(survey, [item]), *spans], [], root)


def _wanted(survey: dict, item: dict, paths: tuple[str, ...]) -> bool:
    origin = survey["files"][survey["closures"][item["closure"]]["members"][0]]
    return entry_points.within(item["entryPoint"]["file"], paths) or entry_points.within(origin, paths)


def declarations(survey: dict, items: Sequence[dict]) -> list[list]:
    """Das declarações que o levantamento guardou para conferir no disco, as dos pontos de entrada listados."""
    files = {item["entryPoint"]["file"] for item in items}
    return [span for span in survey["spans"] if span[0] in files]


def _answer(survey: dict, wanted: Sequence[dict], listed: list[dict], cut: dict, spans: list[list], extra: list[dict], root: str) -> dict:
    stale = freshness.stale_files(root, merged(spans)) if root else ()
    spots = [*survey["blindSpots"], *extra, *(_spot(spot) for spot in blind_spots.from_disk(stale, bool(root)))]
    counts = _counts(survey["declared"], survey["items"], survey["candidates"], survey["closures"], len(wanted), survey["boundariesDeclared"], len(survey["boundaries"]))
    return _shape(survey["graphRevision"], listed, counts, _overlap(survey["files"], survey["owners"], len(survey["items"])), cut, spots, stale, bool(root))


def merged(spans: Iterable[list]) -> list[list]:
    """Os trechos a conferir, um arquivo por linha: a declaração e as relações de um mesmo arquivo viram uma entrada só."""
    found: dict[str, set[tuple]] = {}
    for file, held in spans:
        found.setdefault(file, set()).update(tuple(span) for span in held)
    return [[file, [list(span) for span in sorted(held)]] for file, held in sorted(found.items())]


def summary(survey: dict, item: dict) -> dict:
    """A capacidade de um item do levantamento, em contagens e sem o detalhe."""
    stored = survey["closures"][item["closure"]]
    members = stored["members"]
    bands = Counter(band_of(survey["owners"][at], len(survey["items"])) for at in members)
    strengths = Counter(_STRENGTH_NAMES[code] for _, code in stored["weak"])
    strengths[strength.STRONG] = len(members) - len(stored["weak"])
    inside = set(members)
    touching = Counter(_firmest(survey, touched, inside) for touched in survey["touched"] if not inside.isdisjoint(touched))
    entry = item["entryPoint"]
    called = [(at, call) for at, call in survey["boundaries"] if at in inside]
    reached = Counter(band_of(survey["owners"][at], len(survey["items"])) for at, _ in called)
    return {
        "id": "capability:" + entry["id"],
        "state": CANDIDATE,
        "entryPoint": entry,
        "origin": {"file": survey["files"][members[0]], "basis": item["basis"]},
        "sharedOrigin": sum(1 for other in survey["items"] if other["closure"] == item["closure"]) - 1,
        "closure": {
            "files": len(members),
            "depth": distances_of(stored)[-1],
            **{band: bands.get(band, 0) for band in BANDS},
            "byStrength": {name: strengths.get(name, 0) for name in strength.STRENGTHS},
            "cut": {"omitted": stored["omitted"], "limit": closure.MAX_FILES},
        },
        "boundaries": {"total": len(called), **{band: reached.get(band, 0) for band in BANDS}, "unresolved": sum(1 for _, call in called if not call["resolved"])},
        "tests": {"total": sum(touching.values()), **{band: touching.get(band, 0) for band in BANDS}},
        "detail": None,
    }


def band_of(owners: int, population: int) -> str:
    """A faixa de um arquivo pelo número de pontos de entrada cujo fecho o contém. Com um só ponto de entrada tudo é exclusivo dele."""
    if owners <= 1:
        return EXCLUSIVE
    return CORE if owners >= core_at(population) else SHARED


def core_at(population: int) -> int:
    return -(-population * CORE_PER_TEN // 10)


def _firmest(survey: dict, touched: Sequence[int], inside: set[int]) -> str:
    """A faixa mais própria entre os arquivos do fecho que um teste toca: um teste que toca um arquivo exclusivo é teste desta capacidade."""
    found = {band_of(survey["owners"][at], len(survey["items"])) for at in touched if at in inside}
    return next(band for band in BANDS if band in found)


def strength_of(code: int) -> str:
    """A força que o levantamento guarda por código em ``weak``; quem não está lá é ``strong``."""
    return _STRENGTH_NAMES.get(code, strength.STRONG)


def distances_of(stored: dict) -> list[int]:
    """O salto de cada membro, refeito pela ordem da travessia: o anterior de um arquivo sempre vem antes dele."""
    at = {member: place for place, member in enumerate(stored["members"])}
    found: list[int] = []
    for via in stored["via"]:
        found.append(0 if via < 0 else found[at[via]] + 1)
    return found


def _detail(found: graph_slice.Slice, survey: dict, item: dict, max_files: int) -> tuple[dict, list[list]]:
    """Os arquivos do fecho de uma capacidade (até ``max_files``), os testes que o tocam e as bordas que os arquivos dele escrevem, com o que conferir no disco para as relações listadas."""
    stored = survey["closures"][item["closure"]]
    files, population = survey["files"], len(survey["items"])
    members = stored["members"]
    distances = distances_of(stored)
    weak = {at: _STRENGTH_NAMES[code] for at, code in stored["weak"]}
    kept = range(min(len(members), max_files))
    hops = [Edge(files[stored["via"][at]], files[members[at]], "", "") for at in kept if stored["via"][at] >= 0]
    evidence = found.spans(hops)
    listed = []
    for at in kept:
        file, via = files[members[at]], stored["via"][at]
        seen = evidence.get((files[via], file)) if via >= 0 else None
        listed.append({
            "file": file,
            "distance": distances[at],
            "strength": weak.get(at, strength.STRONG),
            "band": band_of(survey["owners"][members[at]], population),
            "owners": survey["owners"][members[at]],
            "via": files[via] if via >= 0 else None,
            "evidence": [] if seen is None else [{"file": seen.file, "startLine": seen.start_line, "endLine": seen.end_line}],
        })
    inside = set(members)
    tests = [
        {"file": test, "touches": len(inside.intersection(touched)), "band": _firmest(survey, touched, inside)}
        for test, touched in zip(survey["tests"], survey["touched"], strict=True) if not inside.isdisjoint(touched)
    ]
    tests.sort(key=lambda test: (BANDS.index(test["band"]), -test["touches"], test["file"]))
    hop = dict(zip(members, distances, strict=True))
    called = [{**call, "band": band_of(survey["owners"][at], population), "distance": hop[at]} for at, call in survey["boundaries"] if at in inside]
    called.sort(key=lambda call: (BANDS.index(call["band"]), call["distance"], call["file"], call["line"], call["id"]))
    detail = {
        "members": listed,
        "membersCut": {"omitted": len(members) - len(listed), "limit": max_files},
        "tests": tests[:MAX_TESTS],
        "testsCut": {"omitted": max(len(tests) - MAX_TESTS, 0), "limit": MAX_TESTS},
        "boundaries": called[:MAX_BOUNDARIES],
        "boundariesCut": {"omitted": max(len(called) - MAX_BOUNDARIES, 0), "limit": MAX_BOUNDARIES},
    }
    return detail, freshness.spans_of_evidence(evidence.values())


def _counts(declared: int, items: Sequence[dict], candidates: int, closures: Sequence[dict], selected: int = 0, boundaries: int = 0, reached: int = 0) -> dict:
    return {
        "entryPoints": declared,
        "candidates": len(items),
        "selected": selected,
        "skipped": declared - candidates,
        "beyondCeiling": candidates - len(items),
        "origins": len(closures),
        "byBasis": dict(sorted(Counter(item["basis"] for item in items).items())),
        "closuresCut": sum(1 for stored in closures if stored["omitted"]),
        "boundaries": boundaries,
        "boundariesReached": reached,
    }


def _overlap(files: Sequence[str], owners: Sequence[int], population: int) -> dict:
    """Quanto os fechos se sobrepõem, em contagens: quantos arquivos a união tem em cada faixa e, do núcleo comum, os primeiros pelo nome."""
    bands = Counter(band_of(count, population) for count in owners)
    core = [file for file, count in zip(files, owners, strict=True) if band_of(count, population) == CORE]
    return {
        "population": population,
        "coreAt": core_at(population),
        "files": len(files),
        **{band: bands.get(band, 0) for band in BANDS},
        "coreSample": core[:MAX_CORE_SAMPLE],
    }


def _fixed() -> list[blind_spots.BlindSpot]:
    return [blind_spots.BlindSpot(kind, detail) for kind, detail in _FIXED]


def _spot(spot: blind_spots.BlindSpot) -> dict:
    return {"kind": spot.kind, "detail": spot.detail, "where": spot.where}


def _shape(revision: int | None, listed: list[dict], counts: dict, overlap: dict, cut: dict, spots: list[dict], stale: tuple[str, ...], checked: bool) -> dict:
    return {
        "schema": SCHEMA,
        "graphRevision": revision,
        "capabilities": listed,
        "counts": counts,
        "overlap": overlap,
        "cut": cut,
        "blindSpots": spots,
        "stale": {"checked": checked, "files": list(stale)},
        "limitations": list(LIMITATIONS),
    }

