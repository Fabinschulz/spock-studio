"""A superfície do sistema lida do código: as telas, as rotas e os endpoints que ele declara, com o lugar onde cada um está.

Sem modelo e sem executar nada: o texto dos arquivos é lido como o de ``knowledge.structure``. Cada item diz de onde veio
(``file`` e ``line``) e que a origem é o código; o que o código não permite resolver (um caminho montado em tempo de execução)
aparece como não resolvido, com a expressão escrita, em vez de sumir ou de ser adivinhado.

Cobre React Router (rotas em objeto e em ``<Route>``) e ASP.NET (Minimal API com ``MapGroup`` e controllers com ``[Route]``).
Não cobre rotas por arquivo (Next.js, Remix), nem rotas registradas por convenção ou por reflexão: isso fica fora do mapa e
a medição contra o gabarito é quem mostra o quanto.

A leitura tem duas fases, e é a mesma para quem lê os arquivos juntos (a avaliação do sistema, por ``extract``) e para o índice
(``knowledge.extract.entry_points`` grava a primeira fase de cada arquivo e ``knowledge.analysis.entry_points`` faz a segunda na consulta):

- ``read`` lê **um arquivo** e devolve o que ele declara, com cada caminho como foi escrito (``Written``: os pedaços literais e os nomes
  de constante), e as constantes de texto que ele define. Nada aqui depende de outro arquivo.
- ``link`` junta as constantes de todos os arquivos e resolve cada caminho. Uma constante vale pelo nome no projeto inteiro: o mesmo
  nome com valores diferentes em arquivos diferentes não resolve, porque ninguém sabe qual é o que a rota usa.
"""

from __future__ import annotations

import posixpath
import re
from bisect import bisect_right
from collections.abc import Iterable
from dataclasses import asdict, dataclass, field

from knowledge.chunking import is_test_path, language_of

PAGE = "page"
REDIRECT = "redirect"
LAYOUT = "layout"
ENDPOINT = "endpoint"

SCAN_ACK = "ai.surface.scan.ack.v1"
ORIGIN_CODE = "code"
REACT_ROUTER = "react-router"
ASPNET_MINIMAL = "aspnet-minimal"
ASPNET_CONTROLLER = "aspnet-controller"

# Um arquivo gerado ou empacotado não tem rota escrita à mão.
MAX_FILE_BYTES = 1_000_000
# Um pedaço de rota não tem espaço nem passa deste tamanho: uma constante assim (uma mensagem, um texto de tela) fica sem valor, e o
# nome dela conta como desconhecido. É o que impede o índice de guardar os textos do projeto como se fossem caminhos.
MAX_CONSTANT_CHARS = 200
LITERAL = "literal"
CONSTANT = "constant"
# Uma expressão longa não vira uma chave longa: o começo dela, com o número de ordem, já separa as declarações do arquivo.
MAX_KEY_CHARS = 240
_JS = {"typescript", "javascript"}

_JS_TOKEN = re.compile(r"""//[^\n]*|/\*[\s\S]*?\*/|`(?:\\.|[^`\\])*`|"(?:\\.|[^"\\\n])*"|'(?:\\.|[^'\\\n])*'""")
_CS_TOKEN = re.compile(r'''//[^\n]*|/\*[\s\S]*?\*/|"""[\s\S]*?"""|[$@]{1,2}"(?:""|[^"])*"|"(?:\\.|[^"\\\n])*"|'(?:\\.|[^'\\\n])*\'''')
_PLACEHOLDER = re.compile(r'"(\d+)"')

_ROUTER_FILE = re.compile(
    r"react-router|createBrowserRouter|createHashRouter|createMemoryRouter|createRoutesFromElements|\bRouteObject\b|<Route\b"
)
_ROUTE_KEYS = re.compile(r"(?<![\w.])(?:element|Component|lazy|children|index|loader|errorElement|action)\s*:")
_PATH_KEY = re.compile(r"(?<![\w.])path\s*:\s*(?P<expr>[^,\n]+?)\s*(?:,|$)", re.MULTILINE)
_INDEX_KEY = re.compile(r"(?<![\w.])index\s*:\s*true\b")
_CHILDREN_KEY = re.compile(r"(?<![\w.])children\s*:")
_NAVIGATE = re.compile(r'<Navigate\b[^>]*?\bto\s*=\s*(?:"(?P<lit>\d+)"|\{(?P<expr>[^{}]*)\})')
_ELEMENT_TAG = re.compile(r"(?<![\w.])element\s*:\s*<(?P<tag>[A-Z]\w*)")
_COMPONENT_KEY = re.compile(r"(?<![\w.])Component\s*:\s*(?P<name>[A-Z]\w*)")
_LAZY_IMPORT = re.compile(r'\bimport\s*\(\s*"(?P<lit>\d+)"\s*\)')
_JS_IMPORT = re.compile(r'\bimport\s+(?P<clause>[^;"]*?)\s*from\s*"(?P<lit>\d+)"')
_CONST = re.compile(r"\bconst\s+(?P<name>\w+)\s*(?::[^=;{]+)?=\s*")
_SCALAR = re.compile(r'"(?P<lit>\d+)"\s*(?:as\s+const\s*)?(?:;|\n|$)')
_PROPERTY = re.compile(r'(?P<key>[A-Za-z_$][\w$]*|"\d+")\s*:\s*(?:"(?P<lit>\d+)"|(?P<open>\{))')
_JSX_ROUTE = re.compile(r"<(?P<close>/?)Route\b")
_JSX_PATH = re.compile(r'\bpath\s*=\s*(?:"(?P<lit>\d+)"|\{(?P<expr>[^{}]*)\})')
_JSX_INDEX = re.compile(r"\bindex\b(?!\s*=\s*\{\s*false)")
_JSX_ELEMENT = re.compile(r"\belement\s*=\s*\{\s*<(?P<tag>[A-Z]\w*)")
_IDENTIFIER_PATH = re.compile(r"[\w$]+(?:\.[\w$]+)*")

_MAP_VERB = re.compile(r"\.\s*Map(?P<verb>Get|Post|Put|Delete|Patch)\s*\(\s*(?:\"(?P<lit>\d+)\"|(?P<expr>[^,\"()]+?)\s*[,)])")
_MAP_METHODS = re.compile(r"\.\s*MapMethods\s*\(\s*\"(?P<lit>\d+)\"\s*,\s*(?:new\s*(?:string)?\s*\[\s*\]\s*)?[\[{](?P<verbs>[^\]}]*)[\]}]")
_MAP_GROUP = re.compile(r"\.\s*MapGroup\s*\(\s*\"(?P<lit>\d+)\"")
_GROUP_ASSIGN = re.compile(
    r"(?:\b(?:var|RouteGroupBuilder|IEndpointRouteBuilder)\s+)?(?P<name>\w+)\s*=\s*(?P<rhs>[^;=]*?\bMapGroup\b[^;]*);"
)
_ROOT_VARIABLE = re.compile(r"\s*(?:[\w<>]+\s+\w+\s*=\s*|\w+\s*=\s*)?(?P<root>\w+)")
_BUILDER_PARAMETER = re.compile(r"\b(?:RouteGroupBuilder|IEndpointRouteBuilder|WebApplication)\s+(?P<name>\w+)")
_CS_CLASS = re.compile(r"\bclass\s+(?P<name>\w+)(?P<header>[^{;]*)\{")
_CS_ROUTE = re.compile(r"\bRoute\s*\(\s*\"(?P<lit>\d+)\"")
_CS_ATTRIBUTE = re.compile(r"\b(?P<name>Http(?:Get|Post|Put|Delete|Patch|Head|Options)|Route|NonAction)\b(?:\s*\(\s*\"(?P<lit>\d+)\")?")
_CS_TOKEN_SEQUENCE = re.compile(
    r"\[(?P<attr>[^\[\]]*)\]|(?P<bound>[;{}])|(?P<name>[A-Za-z_]\w*)\s*(?:<[^<>()]*(?:<[^<>()]*>[^<>()]*)*>)?\s*\("
)
_CS_CONTROLLER_BASE = re.compile(r"\b(?:ControllerBase|Controller|ApiController)\b")


@dataclass(frozen=True)
class SurfaceItem:
    kind: str
    framework: str
    path: str | None
    file: str
    line: int
    origin: str = ORIGIN_CODE
    method: str | None = None
    resolved: bool = True
    expression: str | None = None
    component: str | None = None
    module: str | None = None
    target: str | None = None
    partial: bool = False
    evidence: str = ""

    def to_dict(self) -> dict:
        return {key: value for key, value in asdict(self).items() if value not in (None, "", False) or key in {"resolved"}}


@dataclass
class SurfaceMap:
    items: list[SurfaceItem] = field(default_factory=list)
    files_read: int = 0
    files_skipped: int = 0

    def of_kind(self, *kinds: str) -> list[SurfaceItem]:
        return [item for item in self.items if item.kind in kinds]

    def to_dict(self) -> dict:
        return {
            "items": [item.to_dict() for item in self.items],
            "filesRead": self.files_read,
            "filesSkipped": self.files_skipped,
            "unresolved": sum(1 for item in self.items if not item.resolved),
        }


@dataclass(frozen=True)
class Written:
    """Um texto como o código o escreve. ``parts`` são os pedaços que o formam, na ordem (``LITERAL`` com o texto, ``CONSTANT`` com o
    nome); ``None`` quando só executando se sabe o valor (interpolação, chamada, condição). ``text`` é o que mostrar se não resolver."""

    text: str
    parts: tuple[tuple[str, str], ...] | None = None


@dataclass(frozen=True)
class Declaration:
    """Uma tela, rota ou endpoint como **um arquivo** o declara, antes de qualquer constante ser resolvida."""

    kind: str
    framework: str
    line: int
    method: str | None = None
    # Os caminhos dos pais que têm caminho, de fora para dentro, e o próprio (ausente numa rota de índice).
    parents: tuple[Written, ...] = ()
    own: Written | None = None
    # Quando um pai não resolve, a rota em objeto mostra o pedaço que falhou; a tag ``<Route>`` mostra o que ela mesma escreve.
    blames_own: bool = False
    component: str | None = None
    # Os especificadores de import de onde o componente vem (o último que leva a um arquivo do projeto vale).
    modules: tuple[str, ...] = ()
    # O ``import()`` de uma tela carregada sob demanda: sem arquivo do projeto que o resolva, fica o texto escrito.
    lazy: str | None = None
    target: Written | None = None
    partial: bool = False
    evidence: str = ""


@dataclass
class FileSurface:
    """O que ``read`` tira de um arquivo: as declarações dele e as constantes de texto que ele define (``None``: nome sem valor que sirva)."""

    path: str
    declarations: list[Declaration] = field(default_factory=list)
    constants: dict[str, str | None] = field(default_factory=dict)
    # Quanto o índice deixou de fora ao gravar o arquivo (``knowledge.extract.entry_points``); a leitura em si nunca corta.
    declarations_cut: int = 0
    constants_cut: int = 0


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
    """O dialeto em que o arquivo é lido (``js`` ou ``csharp``), ou ``None`` quando ele fica de fora: outra linguagem, teste ou grande demais."""
    language = language_of(path)
    if (language not in _JS and language != "csharp") or is_test_path(path) or len(text) > MAX_FILE_BYTES:
        return None
    return "csharp" if language == "csharp" else "js"


def read(path: str, text: str) -> FileSurface | None:
    """A primeira fase, de um arquivo só. ``None`` quando o arquivo não é lido; um arquivo lido sem rota nem constante volta vazio."""
    flavor = reads(path, text)
    if flavor is None:
        return None
    found = FileSurface(path)
    # O texto cru tem tudo o que o mascarado tem (mascarar só apaga comentário e troca string por número): sem o sinal nele, não há o que ler,
    # e montar o ``_Source`` é o que custa.
    if flavor == "js":
        routes = _ROUTER_FILE.search(text) is not None
        if not routes and "const" not in text:
            return found
        source = _Source(path, text, flavor)
        found.constants = _file_constants(source)
        if routes and _ROUTER_FILE.search(source.masked):
            _react_objects(source, found.declarations)
            _react_jsx(source, found.declarations)
    elif ".Map" in text or "Controller" in text:
        source = _Source(path, text, flavor)
        _aspnet_minimal(source, found.declarations)
        _aspnet_controllers(source, found.declarations)
    return found


def link(files: Iterable[FileSurface], known: set[str]) -> list[SurfaceItem]:
    """A segunda fase: resolve cada caminho com as constantes de todos os arquivos e cada componente com os arquivos do projeto (``known``)."""
    items = [item for _, item in linked(files, known)]
    items.sort(key=lambda item: (item.file, item.line, item.path or ""))
    return items


def linked(files: Iterable[FileSurface], known: set[str]) -> list[tuple[str, SurfaceItem]]:
    """Como ``link``, na ordem dos arquivos e com a chave de cada declaração dentro do arquivo dela (``keys``)."""
    read_files = list(files)
    constants = _merge_constants(found.constants for found in read_files)
    items: list[tuple[str, SurfaceItem]] = []
    for found in read_files:
        folder = posixpath.dirname(found.path)
        for key, declaration in zip(keys(found.declarations), found.declarations, strict=True):
            items.append((key, _item(found.path, folder, declaration, constants, known)))
    return items


def keys(declarations: list[Declaration]) -> list[str]:
    """
    O nome de cada declaração dentro do arquivo, estável enquanto o que está escrito não muda: o verbo (ou o tipo) e o caminho como foi
    escrito, com as constantes entre chaves. Não leva a linha: mover a rota de lugar no arquivo não a torna outra. Duas iguais ganham ``#2``, ``#3``.
    """
    found: list[str] = []
    seen: dict[str, int] = {}
    for declaration in declarations:
        pieces = [*declaration.parents, *([declaration.own] if declaration.own is not None else [])]
        if all(piece.parts is not None and all(kind == LITERAL for kind, _ in piece.parts) for piece in pieces):
            value = "/"
            for piece in pieces:
                value = _join(value, "".join(text for _, text in piece.parts or ()))
            spelled = _normalize(value)
        else:
            spelled = "/".join(_spelled(piece) for piece in pieces)
        key = f"{declaration.method or declaration.kind} {spelled}"[:MAX_KEY_CHARS]
        seen[key] = seen.get(key, 0) + 1
        found.append(key if seen[key] == 1 else f"{key} #{seen[key]}")
    return found


def _spelled(written: Written) -> str:
    if written.parts is None:
        return "{" + " ".join(written.text.split()) + "}"
    return "".join(text if kind == LITERAL else "{" + text + "}" for kind, text in written.parts)


def _item(path: str, folder: str, declaration: Declaration, constants: dict[str, str | None], known: set[str]) -> SurfaceItem:
    value, blamed = _resolve(declaration, constants)
    module = None
    if declaration.lazy is not None:
        module = _module_path(folder, declaration.lazy, known) or declaration.lazy
    else:
        for specifier in declaration.modules:
            module = _module_path(folder, specifier, known) or module
    target = _value(declaration.target, constants) if declaration.target is not None else None
    return SurfaceItem(
        kind=declaration.kind,
        framework=declaration.framework,
        path=_normalize(value) if value is not None else None,
        file=path,
        line=declaration.line,
        method=declaration.method,
        resolved=value is not None,
        expression=None if value is not None or blamed is None else blamed.text,
        component=declaration.component,
        module=module,
        target=_normalize(target) if target else None,
        partial=declaration.partial,
        evidence=declaration.evidence,
    )


def _resolve(declaration: Declaration, constants: dict[str, str | None]) -> tuple[str | None, Written | None]:
    """O caminho inteiro, ou ``None`` com o pedaço escrito que não resolveu."""
    value = "/"
    for parent in declaration.parents:
        part = _value(parent, constants)
        if part is None:
            return None, declaration.own if declaration.blames_own else parent
        value = _join(value, part)
    if declaration.own is not None:
        part = _value(declaration.own, constants)
        if part is None:
            return None, declaration.own
        value = _join(value, part)
    return value, None


def _value(written: Written, constants: dict[str, str | None]) -> str | None:
    if written.parts is None:
        return None
    value = ""
    for kind, text in written.parts:
        if kind == CONSTANT:
            found = constants.get(text)
            if found is None:
                return None
            value += found
        else:
            value += text
    return value


def _merge_constants(per_file: Iterable[dict[str, str | None]]) -> dict[str, str | None]:
    """O mesmo nome com valores diferentes (ou sem valor em algum arquivo) vira ``None``: ninguém sabe qual é o que a rota usa."""
    found: dict[str, str | None] = {}
    for constants in per_file:
        for name, value in constants.items():
            found[name] = value if found.get(name, value) == value else None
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
    return _normalize(path).lower()


class _Source:
    def __init__(self, path: str, text: str, flavor: str) -> None:
        self.path = path
        self.flavor = flavor
        self.lines = text.splitlines()
        self.strings: list[tuple[str, bool]] = []
        self.masked = self._mask(text)
        self.pairs = _pairs(self.masked)
        self._breaks = [index for index, char in enumerate(self.masked) if char == "\n"]

    def _mask(self, text: str) -> str:
        pattern = _JS_TOKEN if self.flavor == "js" else _CS_TOKEN

        def replace(match: re.Match) -> str:
            found = match.group(0)
            if found.startswith(("//", "/*")):
                return re.sub(r"[^\n]", " ", found)
            self.strings.append(_literal(found))
            return f'"{len(self.strings) - 1}"' + "\n" * found.count("\n")

        return pattern.sub(replace, text)

    def line_of(self, position: int) -> int:
        return bisect_right(self._breaks, position - 1) + 1

    def evidence(self, line: int) -> str:
        return self.lines[line - 1].strip()[:160] if 0 < line <= len(self.lines) else ""

    def literal(self, number: str) -> tuple[str, bool]:
        return self.strings[int(number)]

    def restore(self, expression: str) -> str:
        return _PLACEHOLDER.sub(
            lambda match: self.strings[int(match.group(1))][0] if int(match.group(1)) < len(self.strings) else "", expression
        ).strip()


def _literal(raw: str) -> tuple[str, bool]:
    """O valor da string escrita e se ele tem trecho montado em tempo de execução (``${}`` ou ``{}`` interpolado)."""
    if raw.startswith('"""'):
        return raw[3:-3], False
    interpolated = raw.startswith("$")
    verbatim = "@" in raw[:2]
    quote = raw.index(raw.lstrip("$@")[0])
    value = raw[quote + 1 : -1]
    if verbatim:
        value = value.replace('""', '"')
    dynamic = ("${" in value) if raw[quote] == "`" else (interpolated and "{" in value)
    return value, dynamic


def _pairs(masked: str) -> dict[int, int]:
    opening = {")": "(", "]": "[", "}": "{"}
    stack: list[int] = []
    found: dict[int, int] = {}
    for index, char in enumerate(masked):
        if char in "([{":
            stack.append(index)
        elif char in opening and stack and masked[stack[-1]] == opening[char]:
            found[stack.pop()] = index
    return found


def _own(masked: str, pairs: dict[int, int], start: int, end: int, blank: str) -> str:
    """O texto entre ``start`` e ``end`` com o miolo dos blocos de ``blank`` apagado; as posições continuam as mesmas."""
    out: list[str] = []
    index = start + 1
    while index < end:
        char = masked[index]
        close = pairs.get(index)
        if char in blank and close is not None and close < end:
            out.append(char)
            out.extend(c if c == "\n" else " " for c in masked[index + 1 : close])
            out.append(masked[close])
            index = close + 1
        else:
            out.append(char)
            index += 1
    return "".join(out)


def _normalize(path: str) -> str:
    cleaned = re.sub(r"/{2,}", "/", "/" + path.strip().lstrip("~"))
    cleaned = cleaned.replace("/~/", "/")
    return cleaned.rstrip("/") or "/"


def _join(prefix: str, part: str) -> str:
    if part.startswith("/"):
        return _normalize(part)
    return _normalize(f"{prefix}/{part}")


def _append(prefix: str, part: str) -> str:
    """Minimal API: o padrão de um ``MapGet`` ou ``MapGroup`` sempre continua o do grupo, mesmo começando com ``/``."""
    return _normalize(f"{prefix}/{part}")


def _written(expression: str, source: _Source) -> Written:
    """A expressão do código (literais somados a nomes de constante) em pedaços; o que não é isso fica sem pedaços, só com o texto."""
    text = source.restore(expression)
    parts: list[tuple[str, str]] = []
    for piece in (part.strip() for part in expression.split("+")):
        literal = re.fullmatch(r'"(\d+)"', piece)
        if literal:
            value, dynamic = source.literal(literal.group(1))
            if dynamic:
                return Written(text)
            parts.append((LITERAL, value))
        elif _IDENTIFIER_PATH.fullmatch(piece):
            parts.append((CONSTANT, piece))
        else:
            return Written(text)
    return Written(text, tuple(parts))


def _file_constants(source: _Source) -> dict[str, str | None]:
    """Textos escritos uma vez no arquivo (``const nome = '/x'`` e os campos de ``const nome = { campo: '/x' }``). O mesmo nome com
    valores diferentes, ou com um valor que não serve de pedaço de rota, fica ``None``."""
    found: dict[str, str | None] = {}

    def keep(name: str, value: str) -> None:
        usable = value if len(value) <= MAX_CONSTANT_CHARS and not any(char.isspace() for char in value) else None
        found[name] = usable if found.get(name, usable) == usable else None

    def walk(source: _Source, prefix: str, opening: int) -> None:
        closing = source.pairs.get(opening)
        if closing is None:
            return
        own = _own(source.masked, source.pairs, opening, closing, "{[")
        for match in _PROPERTY.finditer(own):
            key = match.group("key")
            if key.startswith('"'):
                key = source.literal(key[1:-1])[0]
            if match.group("lit") is not None:
                value, dynamic = source.literal(match.group("lit"))
                if not dynamic:
                    keep(f"{prefix}.{key}", value)
            else:
                walk(source, f"{prefix}.{key}", opening + 1 + match.end() - 1)

    for match in _CONST.finditer(source.masked):
        name, position = match.group("name"), match.end()
        if source.masked[position : position + 1] == "{":
            walk(source, name, position)
            continue
        scalar = _SCALAR.match(source.masked, position)
        if scalar:
            value, dynamic = source.literal(scalar.group("lit"))
            if not dynamic:
                keep(name, value)
    return found


def _imports(source: _Source) -> dict[str, tuple[str, ...]]:
    """Nome importado → os especificadores de onde ele vem, na ordem do arquivo. Qual deles leva a um arquivo do projeto é da segunda fase."""
    names: dict[str, tuple[str, ...]] = {}
    for match in _JS_IMPORT.finditer(source.masked):
        specifier = source.literal(match.group("lit"))[0]
        if not specifier.startswith(("./", "../", "@/", "~/")):
            continue
        clause = match.group("clause")
        default = re.match(r"\s*(\w+)", clause)
        if default and not clause.lstrip().startswith(("{", "*")):
            names[default.group(1)] = (*names.get(default.group(1), ()), specifier)
        for member in re.findall(r"\{([^}]*)\}", clause):
            for piece in member.split(","):
                alias = re.split(r"\s+as\s+", piece.strip())[-1].strip()
                if alias:
                    names[alias] = (*names.get(alias, ()), specifier)
    return names


def _module_path(folder: str, specifier: str, known: set[str]) -> str | None:
    if specifier.startswith(("./", "../")):
        base = posixpath.normpath(posixpath.join(folder, specifier))
    elif specifier.startswith(("@/", "~/")):
        parts = folder.split("/")
        if "src" not in parts:
            return None
        root = "/".join(parts[: len(parts) - parts[::-1].index("src")])
        base = posixpath.normpath(posixpath.join(root, specifier[2:]))
    else:
        return None
    for suffix in ("", ".tsx", ".ts", ".jsx", ".js", "/index.tsx", "/index.ts", "/index.jsx", "/index.js"):
        if base + suffix in known:
            return base + suffix
    return None


def _route(source: _Source, position: int, kind: str, parents: list[Written], own: Written | None, **extra: object) -> Declaration:
    line = source.line_of(position)
    return Declaration(kind=kind, framework=REACT_ROUTER, line=line, parents=tuple(parents), own=own, evidence=source.evidence(line), **extra)


def _redirect_target(source: _Source, navigate: re.Match) -> Written:
    if navigate.group("lit"):
        text = source.literal(navigate.group("lit"))[0]
        return Written(text, ((LITERAL, text),))
    return _written(navigate.group("expr") or "", source)


def _react_objects(source: _Source, items: list[Declaration]) -> None:
    masked, pairs = source.masked, source.pairs
    objects = sorted(index for index, char in enumerate(masked) if char == "{" and index in pairs)
    parents: dict[int, int | None] = {}
    stack: list[int] = []
    for opening in objects:
        while stack and pairs[stack[-1]] < opening:
            stack.pop()
        parents[opening] = stack[-1] if stack else None
        stack.append(opening)

    details: dict[int, dict] = {}
    for opening in objects:
        closing = pairs[opening]
        own = _own(masked, pairs, opening, closing, "{[")
        if not _ROUTE_KEYS.search(own):
            continue
        path = _PATH_KEY.search(own)
        index = _INDEX_KEY.search(own) is not None
        if path is None and not index:
            continue
        details[opening] = {
            "expression": path.group("expr") if path else None,
            "index": index,
            "children": _CHILDREN_KEY.search(own) is not None,
            "text": _own(masked, pairs, opening, closing, "["),
        }
    imports = _imports(source)
    written = {opening: _written(info["expression"], source) for opening, info in details.items() if info["expression"] is not None}

    for opening, info in details.items():
        chain: list[int] = []
        parent = parents[opening]
        while parent is not None:
            if parent in written:
                chain.append(parent)
            parent = parents[parent]
        text = info["text"]
        navigate = _NAVIGATE.search(text)
        component = _ELEMENT_TAG.search(text) or _COMPONENT_KEY.search(text)
        lazy = _LAZY_IMPORT.search(text)
        extra: dict[str, object] = {}
        if component:
            name = component.groupdict().get("tag") or component.groupdict().get("name")
            extra["component"] = name
            extra["modules"] = imports.get(name, ())
        if lazy:
            extra["lazy"] = source.literal(lazy.group("lit"))[0]
        if info["index"]:
            kind = PAGE
        elif navigate:
            kind = REDIRECT
        elif info["children"]:
            kind = LAYOUT
        else:
            kind = PAGE
        if navigate:
            extra = {"target": _redirect_target(source, navigate)}
        items.append(_route(source, opening, kind, [written[ancestor] for ancestor in reversed(chain)], written.get(opening), **extra))


def _react_jsx(source: _Source, items: list[Declaration]) -> None:
    masked = source.masked
    imports = _imports(source)
    stack: list[dict] = []

    def declare(frame: dict, kind: str) -> Declaration:
        return _route(source, frame["position"], kind, frame["parents"], frame["own"], blames_own=True, **frame["extra"])

    for match in _JSX_ROUTE.finditer(masked):
        if match.group("close"):
            if not stack:
                continue
            frame = stack.pop()
            items.append(declare(frame, LAYOUT if frame["children"] else frame["kind"]))
            continue
        end, depth = match.end(), 0
        while end < len(masked):
            char = masked[end]
            if char == "{":
                depth += 1
            elif char == "}":
                depth -= 1
            elif char == ">" and depth <= 0:
                break
            end += 1
        tag = masked[match.end() : end]
        self_closing = tag.rstrip().endswith("/")
        parents = [frame["own"] for frame in stack if frame["own"] is not None]
        path = _JSX_PATH.search(tag)
        expression = None
        if path:
            expression = f'"{path.group("lit")}"' if path.group("lit") is not None else path.group("expr")
        navigate = _NAVIGATE.search(tag)
        extra: dict[str, object] = {}
        element = _JSX_ELEMENT.search(tag)
        if element:
            extra["component"] = element.group("tag")
            extra["modules"] = imports.get(element.group("tag"), ())
        kind = REDIRECT if navigate else PAGE
        if navigate:
            extra = {"target": _redirect_target(source, navigate)}
        if stack:
            stack[-1]["children"] = True
        frame = {
            "position": match.start(),
            "parents": parents,
            "own": _written(expression, source) if expression else None,
            "children": False,
            "kind": kind,
            "extra": extra,
        }
        if self_closing:
            if path or _JSX_INDEX.search(tag):
                items.append(declare(frame, kind))
            continue
        stack.append(frame)
    # Uma tag aberta que nunca fechou é um arquivo que o texto não deixa ler direito: o que se sabe dela é o que está escrito.
    for frame in stack:
        items.append(declare(frame, frame["kind"]))


def _aspnet_endpoint(
    source: _Source,
    position: int,
    framework: str,
    method: str | None,
    path: str | None,
    expression: str | None,
    handler: str | None = None,
    partial: bool = False,
) -> Declaration:
    line = source.line_of(position)
    if path is not None:
        normalized = _normalize(path)
        own = Written(normalized, ((LITERAL, normalized),))
    else:
        own = Written(expression or "")
    return Declaration(
        kind=ENDPOINT, framework=framework, line=line, method=method, own=own, component=handler, partial=partial, evidence=source.evidence(line)
    )


def _statement_start(masked: str, position: int) -> int:
    return max(masked.rfind(char, 0, position) for char in ";{}") + 1


def _group_prefixes(source: _Source) -> dict[str, str]:
    found: dict[str, str] = {}
    for match in _GROUP_ASSIGN.finditer(source.masked):
        found[match.group("name")] = _chain_prefix(source, match.group("rhs"), found)
    return found


def _chain_prefix(source: _Source, text: str, groups: dict[str, str]) -> str:
    root = _ROOT_VARIABLE.match(text)
    prefix = groups.get(root.group("root"), "") if root else ""
    for group in _MAP_GROUP.finditer(text):
        prefix = _append(prefix, source.literal(group.group("lit"))[0])
    return prefix


def _aspnet_minimal(source: _Source, items: list[Declaration]) -> None:
    masked = source.masked
    if ".Map" not in masked:
        return
    groups = _group_prefixes(source)
    parameters = {match.group("name") for match in _BUILDER_PARAMETER.finditer(masked)}

    def context(position: int) -> tuple[str, bool]:
        before = masked[_statement_start(masked, position) : position]
        root = _ROOT_VARIABLE.match(before)
        name = root.group("root") if root else ""
        return _chain_prefix(source, before, groups), name in parameters and name not in groups

    for match in _MAP_VERB.finditer(masked):
        prefix, partial = context(match.start())
        verb = match.group("verb").upper()
        if match.group("lit") is not None:
            text, dynamic = source.literal(match.group("lit"))
            path = None if dynamic else _append(prefix, text)
            items.append(_aspnet_endpoint(source, match.start(), ASPNET_MINIMAL, verb, path, text if dynamic else None, partial=partial))
        else:
            items.append(_aspnet_endpoint(source, match.start(), ASPNET_MINIMAL, verb, None, match.group("expr").strip(), partial=partial))
    for match in _MAP_METHODS.finditer(masked):
        prefix, partial = context(match.start())
        text, dynamic = source.literal(match.group("lit"))
        path = None if dynamic else _append(prefix, text)
        for verb in _PLACEHOLDER.findall(match.group("verbs")):
            items.append(
                _aspnet_endpoint(
                    source, match.start(), ASPNET_MINIMAL, source.literal(verb)[0].upper(), path, text if dynamic else None, partial=partial
                )
            )


def _aspnet_controllers(source: _Source, items: list[Declaration]) -> None:
    masked, pairs = source.masked, source.pairs
    for match in _CS_CLASS.finditer(masked):
        opening = match.end() - 1
        closing = pairs.get(opening)
        if closing is None:
            continue
        before = masked[_statement_start(masked, match.start()) : match.start()]
        name = match.group("name")
        controller = (
            name.endswith("Controller") or _CS_CONTROLLER_BASE.search(match.group("header")) or re.search(r"\bApiController\b", before)
        )
        if not controller or re.search(r"\babstract\b", before):
            continue
        base = re.sub(r"Controller$", "", name)
        route = _CS_ROUTE.search(before)
        class_template = source.literal(route.group("lit"))[0] if route else None
        body = _own(masked, pairs, opening, closing, "{")
        _controller_actions(source, body, opening + 1, base, class_template, items)


def _controller_actions(
    source: _Source, body: str, offset: int, controller: str, class_template: str | None, items: list[SurfaceItem]
) -> None:
    pending: list[re.Match] = []
    chunk_start = 0
    position = 0
    while True:
        match = _CS_TOKEN_SEQUENCE.search(body, position)
        if match is None:
            return
        if match.group("attr") is not None:
            pending.extend(_CS_ATTRIBUTE.finditer(match.group("attr")))
            chunk_start = match.end()
            position = match.end()
        elif match.group("bound") is not None:
            pending, chunk_start, position = [], match.end(), match.end()
        else:
            modifiers = body[chunk_start : match.start()]
            closing = source.pairs.get(offset + match.end() - 1)
            position = max(match.end(), closing - offset + 1) if closing is not None else match.end()
            attributes, pending = pending, []
            chunk_start = position
            if not re.search(r"\bpublic\b", modifiers) or any(a.group("name") == "NonAction" for a in attributes):
                continue
            action = match.group("name")
            route = next((a for a in attributes if a.group("name") == "Route"), None)
            for attribute in attributes:
                if not attribute.group("name").startswith("Http"):
                    continue
                template = attribute.group("lit") if attribute.group("lit") is not None else (route.group("lit") if route else None)
                items.append(
                    _action_item(
                        source, offset + match.start(), controller, action, attribute.group("name")[4:].upper(), template, class_template
                    )
                )
            if route and not any(a.group("name").startswith("Http") for a in attributes):
                items.append(_action_item(source, offset + match.start(), controller, action, None, route.group("lit"), class_template))


def _action_item(
    source: _Source, position: int, controller: str, action: str, method: str | None, template: str | None, class_template: str | None
) -> Declaration:
    action_text = source.literal(template)[0] if template is not None else None
    class_text = _tokens(class_template, controller, action) if class_template is not None else None
    if action_text is not None:
        action_text = _tokens(action_text, controller, action)
    if action_text is not None and (action_text.startswith(("/", "~/"))):
        path = action_text
    elif class_text is not None:
        path = f"{class_text}/{action_text}" if action_text else class_text
    elif action_text is not None:
        path = action_text
    else:
        path = f"{controller}/{action}"
    return _aspnet_endpoint(
        source,
        position,
        ASPNET_CONTROLLER,
        method,
        path,
        None,
        handler=f"{controller}Controller.{action}",
        partial=class_template is None and action_text is None,
    )


def _tokens(template: str, controller: str, action: str) -> str:
    return template.replace("[controller]", controller).replace("[action]", action)
