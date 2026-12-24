"""Flutter lido de um arquivo: as telas que o código declara com um caminho, nas formas públicas mais comuns de roteamento.

- Rotas nomeadas do ``Navigator`` (``flutter-navigator``): a tabela ``routes: { '/x': (context) => Tela() }`` do aplicativo, a mesma tabela
  declarada à parte (``Map<String, WidgetBuilder>``), o ``home:`` (a tela de ``/``) e o ``onGenerateRoute`` que escolhe pela ``settings.name``
  (``switch`` com ``case``, ``switch`` de expressão e ``if`` com ``==``).
- ``go_router`` (``go-router``): ``GoRoute(path: ...)``, com o caminho dos pais quando a rota está dentro de ``routes: [...]``.
- GetX (``getx``): ``GetPage(name: ...)``, com o nome dos pais quando está dentro de ``children: [...]``.
- ``auto_route`` (``auto-route``): a lista de rotas do roteador, ``AutoRoute(path: ..., page: TelaRoute.page)`` e as irmãs (``CustomRoute``,
  ``RedirectRoute``...), com o caminho dos pais quando está dentro de ``children: [...]``. A rota sem ``path`` tem um caminho que o pacote gera do
  nome: sai como não resolvida, com a página escrita. O componente é o nome da rota gerada (``TelaRoute``); o arquivo da tela é o da classe
  anotada com ``@RoutePage`` que gera esse nome (``screens``), pela regra padrão do pacote (``Page`` ou ``Screen`` vira ``Route``) ou pelo ``name`` escrito.

O caminho fica como foi escrito: o nome de constante (``Routes.home``) é resolvido na segunda fase, e o que só existe em execução (interpolação,
chamada) sai como não resolvido. Fora do alcance, e dito nos pontos cegos de quem consulta: o redirecionamento que o ``initial: true`` do
``auto_route`` cria, Flutter Modular, Beamer, e a tela aberta por ``Navigator.push`` com uma rota sem nome, que não tem caminho nenhum.
"""

from __future__ import annotations

import re

from knowledge.surface.records import AUTO_ROUTE, FLUTTER_NAVIGATOR, GETX, GO_ROUTER, LITERAL, PAGE, REDIRECT, Declaration, Written
from knowledge.surface.source import Source, as_written, shallow

# O sinal no texto cru: sem ele o arquivo não é mascarado, que é o que custa.
SIGNS = re.compile(r"\bGoRoute\s*\(|\bGetPage\s*\(|\bauto_route\b|\broutes\s*:|\bWidgetBuilder\b|String\s*,\s*Widget\s+Function\b|\bRouteSettings\b|\bhome\s*:")

_EXPRESSION = r'(?:"\d+"|[\w$.]+)(?:\s*\+\s*(?:"\d+"|[\w$.]+))*'
_GO_ROUTE = re.compile(r"\bGoRoute\s*\(")
_GET_PAGE = re.compile(r"\bGetPage\s*\(")
# As rotas do ``auto_route`` têm nomes comuns (``CustomRoute``): só valem no arquivo que importa o pacote.
_AUTO_ROUTE_PACKAGE = "package:auto_route/"
_AUTO_ROUTE = re.compile(r"\b(?:Auto|Custom|Material|Cupertino|Adaptive|Redirect)Route\s*\(")
_REDIRECT_ROUTE = re.compile(r"\bRedirectRoute\s*\($")
_REDIRECT_TO = re.compile(rf"(?<![\w.])redirectTo\s*:\s*(?P<expr>{_EXPRESSION})")
_ROUTE_SCREEN = re.compile(
    r"@RoutePage\s*\((?P<arguments>[^()]*)\)\s*(?:@\w+(?:\s*\([^()]*\))?\s*)*(?:(?:abstract|base|final|sealed|interface)\s+)*class\s+(?P<name>\w+)"
)
_SCREEN_NAME = re.compile(r'(?<![\w.])name\s*:\s*"(?P<text>\d+)"')
_ROUTE_PAGE = re.compile(r"(?<![\w.])page\s*:\s*(?P<expr>(?P<name>[A-Z]\w*)\s*\.\s*page)\b")
_PATH_ARGUMENT = re.compile(rf"(?<![\w.])path\s*:\s*(?P<expr>{_EXPRESSION}|[^,\n]+?)\s*(?:,|$)", re.MULTILINE)
_NAME_ARGUMENT = re.compile(rf"(?<![\w.])name\s*:\s*(?P<expr>{_EXPRESSION}|[^,\n]+?)\s*(?:,|$)", re.MULTILINE)
_BUILDER = re.compile(r"(?<![\w.])(?:builder|pageBuilder|page)\s*:")
_REDIRECT_ARGUMENT = re.compile(r"(?<![\w.])redirect\s*:")
_BUILT = re.compile(r"=>\s*(?:const\s+)?(?P<name>[A-Z]\w*)\s*[(.]")
_APP = re.compile(r"\b(?:MaterialApp|CupertinoApp|WidgetsApp|GetMaterialApp|GetCupertinoApp)\s*\(")
_HOME = re.compile(r"(?<![\w.])home\s*:\s*(?:const\s+)?(?P<name>[A-Z]\w*)\s*\(")
_BUILDER_TYPE = r"(?:WidgetBuilder|Widget\s+Function\s*\(\s*BuildContext(?:\s+\w+)?\s*\))"
_TABLE_TYPE = rf"<\s*String\s*,\s*{_BUILDER_TYPE}\s*>"
# A tabela no argumento ``routes:``, no literal tipado, e na variável, no getter ou na função que a devolve.
_ROUTE_TABLE = re.compile(
    r"\broutes\s*:\s*(?:<[^<>{}]*>\s*)?\{"
    rf"|{_TABLE_TYPE}\s*\{{"
    rf"|\bMap\s*{_TABLE_TYPE}\s*(?:get\s+)?\w+\s*(?:\([^()]*\)\s*)?(?:=>\s*|=\s*|\{{\s*return\s*)\{{"
)
_TABLE_ENTRY = re.compile(rf"(?:^|[,{{])\s*(?P<expr>{_EXPRESSION})\s*:\s*\(")
_SETTINGS = re.compile(r"\bRouteSettings\s+(?P<name>\w+)")
_CASE = re.compile(rf"\bcase\s+(?P<expr>{_EXPRESSION})\s*:")
_ARM = re.compile(rf"(?:^|[,{{])\s*(?P<expr>{_EXPRESSION})\s*=>")


def declare(source: Source, items: list[Declaration]) -> None:
    _nested(source, _GO_ROUTE, _PATH_ARGUMENT, GO_ROUTER, items)
    _nested(source, _GET_PAGE, _NAME_ARGUMENT, GETX, items)
    if any(_AUTO_ROUTE_PACKAGE in text for text, _ in source.strings):
        _generated(source, items)
    _named_routes(source, items)
    _generated_routes(source, items)
    items.sort(key=lambda item: item.line)


def screens(source: Source) -> tuple[str, ...]:
    """Os nomes das rotas que o ``auto_route`` gera das classes anotadas com ``@RoutePage`` no arquivo."""
    found: list[str] = []
    for match in _ROUTE_SCREEN.finditer(source.masked):
        named = _SCREEN_NAME.search(match.group("arguments"))
        if named:
            found.append(source.literal(named.group("text"))[0])
            continue
        # A regra padrão do pacote (``replaceInRouteName: 'Page|Screen,Route'``); com outra regra no roteador o nome não casa, e a tela fica sem arquivo.
        generated = re.sub(r"Page|Screen", "Route", match.group("name"))
        found.append(generated if generated != match.group("name") else match.group("name") + "Route")
    return tuple(dict.fromkeys(found))


def _page(source: Source, position: int, framework: str, own: Written, parents: tuple[Written, ...] = (), text: str = "", kind: str = PAGE) -> Declaration:
    line = source.line_of(position)
    built = _BUILT.search(text)
    return Declaration(
        kind=kind, framework=framework, line=line, parents=parents, own=own, component=built.group("name") if built else None, evidence=source.evidence(line)
    )


def _nested(source: Source, call: re.Pattern, argument: re.Pattern, framework: str, items: list[Declaration]) -> None:
    """Uma chamada por rota (``GoRoute(...)``, ``GetPage(...)``), com o caminho num argumento nomeado; a que está dentro de outra herda o caminho dela."""
    masked, pairs = source.masked, source.pairs
    calls: list[tuple[int, int, Written | None, str]] = []
    for match in call.finditer(masked):
        opening = match.end() - 1
        closing = pairs.get(opening)
        if closing is None:
            continue
        text = shallow(masked, pairs, opening, closing, "([{")
        found = argument.search(text)
        calls.append((opening, closing, as_written(found.group("expr"), source) if found else None, text))
    for opening, closing, own, text in calls:
        if own is None:
            continue
        parents = tuple(path for start, end, path, _ in calls if start < opening and closing < end and path is not None)
        # Uma rota só com ``redirect`` e sem tela leva a outra: o destino é decidido em execução e não está escrito.
        kind = REDIRECT if _REDIRECT_ARGUMENT.search(text) and not _BUILDER.search(text) else PAGE
        items.append(_page(source, opening, framework, own, parents, text, kind))


def _generated(source: Source, items: list[Declaration]) -> None:
    """A lista de rotas do ``auto_route``: o caminho é escrito, a tela é a rota que o pacote gera da classe anotada (``TelaRoute.page``)."""
    masked, pairs = source.masked, source.pairs
    calls: list[tuple[int, int, Written, str, bool]] = []
    for match in _AUTO_ROUTE.finditer(masked):
        opening = match.end() - 1
        closing = pairs.get(opening)
        if closing is None:
            continue
        text = shallow(masked, pairs, opening, closing, "([{")
        path, page = _PATH_ARGUMENT.search(text), _ROUTE_PAGE.search(text)
        if path is None and page is None:
            continue
        # Sem ``path`` o pacote gera o caminho do nome da rota: só ele sabe qual é, e o que fica escrito é a página.
        own = as_written(path.group("expr"), source) if path else Written(" ".join(page.group("expr").split()))
        calls.append((opening, closing, own, text, bool(_REDIRECT_ROUTE.search(match.group()))))
    for opening, closing, own, text, redirects in calls:
        parents = tuple(path for start, end, path, _, _ in calls if start < opening and closing < end)
        line = source.line_of(opening)
        page, target = _ROUTE_PAGE.search(text), _REDIRECT_TO.search(text) if redirects else None
        items.append(Declaration(
            kind=REDIRECT if redirects else PAGE, framework=AUTO_ROUTE, line=line, parents=parents, own=own, component=page.group("name") if page else None,
            target=as_written(target.group("expr"), source) if target else None, evidence=source.evidence(line),
        ))


def _named_routes(source: Source, items: list[Declaration]) -> None:
    masked, pairs = source.masked, source.pairs
    for match in _APP.finditer(masked):
        opening = match.end() - 1
        closing = pairs.get(opening)
        home = _HOME.search(shallow(masked, pairs, opening, closing, "([{")) if closing is not None else None
        if home:
            line = source.line_of(opening + 1 + home.start())
            items.append(Declaration(
                kind=PAGE, framework=FLUTTER_NAVIGATOR, line=line, own=Written("/", ((LITERAL, "/"),)), component=home.group("name"), evidence=source.evidence(line)
            ))
    seen: set[int] = set()
    for match in _ROUTE_TABLE.finditer(masked):
        opening = match.end() - 1
        closing = pairs.get(opening)
        if closing is None or opening in seen:
            continue
        seen.add(opening)
        text = shallow(masked, pairs, opening, closing, "([{")
        entries = list(_TABLE_ENTRY.finditer(text))
        for index, entry in enumerate(entries):
            until = entries[index + 1].start() if index + 1 < len(entries) else len(text)
            position = opening + 1 + entry.start("expr")
            items.append(_page(source, position, FLUTTER_NAVIGATOR, as_written(entry.group("expr"), source), text=text[entry.end() : until]))


def _generated_routes(source: Source, items: list[Declaration]) -> None:
    """``onGenerateRoute``: as rotas são os valores com que o código compara o nome pedido (``settings.name``)."""
    masked, pairs = source.masked, source.pairs
    for settings in dict.fromkeys(match.group("name") for match in _SETTINGS.finditer(masked)):
        name = rf"\b{re.escape(settings)}\s*\.\s*name\b"
        for match in re.finditer(rf"\bswitch\s*\(\s*{name}\s*\)\s*\{{", masked):
            opening = match.end() - 1
            closing = pairs.get(opening)
            if closing is None:
                continue
            text = shallow(masked, pairs, opening, closing, "([{")
            for found in (*_CASE.finditer(text), *_ARM.finditer(text)):
                if found.group("expr") not in ("_", "null"):
                    items.append(_page(source, opening + 1 + found.start("expr"), FLUTTER_NAVIGATOR, as_written(found.group("expr"), source)))
        for match in re.finditer(rf"{name}\s*==\s*(?P<expr>{_EXPRESSION})", masked):
            if match.group("expr") != "null":
                items.append(_page(source, match.start("expr"), FLUTTER_NAVIGATOR, as_written(match.group("expr"), source)))
