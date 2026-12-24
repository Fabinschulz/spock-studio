"""A superfície do sistema lida do código: as telas, as rotas e os endpoints que ele declara, com o lugar onde cada um está.

Sem modelo e sem executar nada: o texto dos arquivos é lido como o de ``knowledge.structure``. Cada item diz de onde veio
(``file`` e ``line``) e que a origem é o código; o que o código não permite resolver (um caminho montado em tempo de execução)
aparece como não resolvido, com a expressão escrita, em vez de sumir ou de ser adivinhado.

Cobre React Router (rotas em objeto e em ``<Route>``), ASP.NET (Minimal API com ``MapGroup`` e controllers com ``[Route]``), as rotas
por arquivo do Next.js (``app/`` e ``pages/``, só em pasta com ``next.config``) e as rotas do Flutter (rotas nomeadas do ``Navigator``,
``go_router`` e GetX). Não cobre rota por arquivo de outro framework (Remix, Nuxt, SvelteKit), nem rotas registradas por convenção, por
reflexão ou por código gerado: isso fica fora do mapa e a medição contra o gabarito é quem mostra o quanto.

A leitura tem duas fases, e é a mesma para quem lê os arquivos juntos (a avaliação do sistema, por ``extract``) e para o índice
(``knowledge.extract.entry_points`` grava a primeira fase de cada arquivo e ``knowledge.analysis.entry_points`` faz a segunda na consulta):

- ``read`` lê **um arquivo** e devolve o que ele declara, com cada caminho como foi escrito (``Written``: os pedaços literais e os nomes
  de constante), e as constantes de texto que ele define. Nada aqui depende de outro arquivo.
- ``link`` junta as constantes de todos os arquivos e resolve cada caminho. Uma constante vale pelo nome no projeto inteiro: o mesmo
  nome com valores diferentes em arquivos diferentes não resolve, porque ninguém sabe qual é o que a rota usa. É também onde entra a rota
  por arquivo: ela vem da lista de arquivos do projeto, e não do texto de nenhum deles.

Um módulo por responsabilidade: ``records`` (o que se guarda), ``source`` (o texto mascarado), ``constants``, um leitor por framework
(``react_router``, ``aspnet``, ``nextjs``, ``flutter``) e ``linking`` (a segunda fase).
"""

from __future__ import annotations

from knowledge.chunking import is_test_path, language_of
from knowledge.surface import aspnet, constants, flutter, nextjs, react_router
from knowledge.surface.linking import keys, link, linked
from knowledge.surface.records import (
    ASPNET_CONTROLLER,
    ASPNET_MINIMAL,
    AUTO_ROUTE,
    BY_FILE,
    CONSTANT,
    ENDPOINT,
    FLUTTER_NAVIGATOR,
    GETX,
    GO_ROUTER,
    LAYOUT,
    LITERAL,
    MAX_CONSTANT_CHARS,
    MAX_FILE_BYTES,
    MAX_KEY_CHARS,
    NEXT_APP,
    NEXT_PAGES,
    ORIGIN_CODE,
    PAGE,
    REACT_ROUTER,
    REDIRECT,
    SCAN_ACK,
    Declaration,
    FileSurface,
    SurfaceItem,
    SurfaceMap,
    Written,
)
from knowledge.surface.source import CSHARP, DART, JS, normalize, shared_source

__all__ = [
    "ASPNET_CONTROLLER", "ASPNET_MINIMAL", "AUTO_ROUTE", "BY_FILE", "CONSTANT", "ENDPOINT", "FLUTTER_NAVIGATOR", "GETX", "GO_ROUTER", "LAYOUT", "LITERAL",
    "MAX_CONSTANT_CHARS", "MAX_FILE_BYTES", "MAX_KEY_CHARS",
    "NEXT_APP", "NEXT_PAGES", "ORIGIN_CODE", "PAGE", "REACT_ROUTER", "REDIRECT", "SCAN_ACK", "Declaration", "FileSurface", "SurfaceItem", "SurfaceMap",
    "Written", "coverage", "extract", "keys", "link", "linked", "read", "reads", "scan",
]

_FLAVORS = {"typescript": JS, "javascript": JS, "csharp": CSHARP, "dart": DART}
# Código gerado de Dart (serialização, classes imutáveis, rotas de anotação): não tem rota escrita à mão.
_GENERATED_DART = (".g.dart", ".freezed.dart", ".gr.dart")


def extract(files: list[dict]) -> SurfaceMap:
    """``files`` são as fontes do índice (``path`` e ``text``). Arquivos de teste e os grandes demais ficam de fora."""
    result = SurfaceMap()
    read_files: list[FileSurface] = []
    for file in files:
        found = read(file["path"], file.get("text") or "")
        if found is None:
            result.files_skipped += 1
            continue
        read_files.append(found)
        result.files_read += 1
    result.items = link(read_files, {file["path"] for file in files})
    return result


def reads(path: str, text: str) -> str | None:
    """O dialeto em que o arquivo é lido (``js``, ``csharp`` ou ``dart``), ou ``None`` quando ele fica de fora: outra linguagem, teste, gerado ou grande demais."""
    flavor = _FLAVORS.get(language_of(path))
    if flavor is None or is_test_path(path) or len(text) > MAX_FILE_BYTES or (flavor == DART and path.endswith(_GENERATED_DART)):
        return None
    return flavor


def read(path: str, text: str) -> FileSurface | None:
    """A primeira fase, de um arquivo só. ``None`` quando o arquivo não é lido; um arquivo lido sem rota nem constante volta vazio."""
    flavor = reads(path, text)
    if flavor is None:
        return None
    found = FileSurface(path)
    # O texto cru tem tudo o que o mascarado tem (mascarar só apaga comentário e troca string por número): sem o sinal nele, não há o que ler,
    # e montar o ``Source`` é o que custa.
    if flavor == JS:
        routes = react_router.ROUTER_FILE.search(text) is not None
        handler = nextjs.is_route_handler(path)
        if not (routes or handler or "const" in text):
            return found
        source = shared_source(path, text, flavor)
        found.constants = constants.javascript(source)
        if routes:
            react_router.declare(source, found.declarations)
        if handler:
            nextjs.declare(source, found.declarations)
    elif flavor == DART:
        routes = flutter.SIGNS.search(text) is not None
        if routes or constants.DART_SIGN.search(text):
            source = shared_source(path, text, flavor)
            found.constants = constants.dart(source)
            if routes:
                flutter.declare(source, found.declarations)
                found.screens = flutter.screens(source)
    elif ".Map" in text or "Controller" in text:
        aspnet.declare(shared_source(path, text, flavor), found.declarations)
    return found


def scan(sources: list[dict]) -> dict:
    """A resposta do endpoint do motor: o mapa inteiro, com o schema do ack."""
    return {"schema": SCAN_ACK, **extract(sources).to_dict()}


def coverage(items: list[SurfaceItem], expected: list[str], *kinds: str) -> dict:
    """Quantas das ``expected`` (caminhos do gabarito) o mapa achou, e o que achou a mais. Caminho comparado sem caixa."""
    wanted = kinds or (PAGE, REDIRECT)
    found = {_comparable(item.path) for item in items if item.kind in wanted and item.path}
    truth = {_comparable(path) for path in expected}
    return {
        "expected": len(truth),
        "found": len(truth & found),
        "missing": sorted(truth - found),
        "extra": sorted(found - truth),
        "recall": round(len(truth & found) / len(truth), 4) if truth else None,
    }


def _comparable(path: str) -> str:
    return normalize(path).lower()
