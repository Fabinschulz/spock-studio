"""O mapa estrutural do projeto: o que cada arquivo oferece e do que ele depende, tirado do próprio texto, sem modelo.

Cada arquivo gera as suas linhas sozinho (``extract``), sem olhar os outros: ele diz por quais chaves pode ser achado
(``provides``) e quais chaves procura (``edges``). Quem liga uma ponta à outra é a consulta (``knowledge.graph``), então
reindexar um arquivo refaz só as linhas dele.

Chaves:

- ``path:<caminho sem extensão>``: import relativo de TypeScript, JavaScript e Python.
- ``ts:<especificador>``: import de TypeScript e JavaScript que não é relativo (pacote npm ou alias), como foi escrito. Um arquivo
  lê só a si, e o alias depende do ``tsconfig.json``, então quem liga é a consulta; ver ``knowledge.tsalias``.
- ``py:<módulo.pontuado>``: import absoluto de Python. O arquivo oferece todos os sufixos do próprio caminho, porque a raiz
  dos imports não está escrita em lugar nenhum.
- ``cs:<Tipo>`` com o namespace no escopo: em C# a dependência é o tipo citado com o namespace dele à vista.
- ``csglobal:<namespace>``: um ``global using`` de C#, que vale para o projeto inteiro; ligado na consulta, ver ``knowledge.csproject``.
- ``csq:<namespace>.<Tipo>``: tipo de C# citado pelo nome totalmente qualificado, sem ``using``.
- ``csx:<TipoDoReceptor>.<Método>``: método de extensão de C#; só liga quando um único arquivo com o namespace à vista o declara.
- ``jvm:<pacote>.<Tipo>``: import de Java e Kotlin.
- ``name:<nome>``: a convenção de nome que liga o teste ao arquivo testado.
- ``dart:<caminho>`` e ``dartpkg:<pacote>``: import ``package:`` de Dart; ver ``knowledge.extract.dart``.
"""

from __future__ import annotations

import ast
import posixpath
import re
import sys
from bisect import bisect_left, bisect_right
from dataclasses import dataclass, field

from knowledge.chunking import is_test_path, language_of
from knowledge.code_metrics import FileMetrics
from knowledge.external.records import FileCalls
from knowledge.surface import FileSurface

IMPORTS = "imports"
USES = "uses"
TESTS = "tests"

# Um arquivo gerado com milhares de nomes não pode encher o mapa sozinho.
MAX_EDGES = 400
_PY_SUFFIXES = 6
_CODE = {"python", "csharp", "typescript", "javascript", "java", "kotlin"}
# As linguagens que a camada léxica lê (o JSON só oferece o caminho, para quem o importa).
LEXICAL_LANGUAGES = frozenset(_CODE | {"json"})
# As linguagens cujas relações alguma camada de ``knowledge.extract`` lê.
MAPPED_LANGUAGES = LEXICAL_LANGUAGES | {"dart"}
# Código que o índice guarda como texto puro: nenhum extrator lê as relações dele, então não entra no mapa.
UNMAPPED_EXTENSIONS = {
    "go": "go", "rb": "ruby", "php": "php", "rs": "rust", "swift": "swift", "c": "c", "h": "c", "cpp": "c++", "cc": "c++",
    "hpp": "c++", "scala": "scala", "lua": "lua", "sh": "shell", "ps1": "powershell", "sql": "sql",
    "html": "html", "css": "css", "scss": "scss", "vue": "vue", "svelte": "svelte", "tf": "terraform", "vb": "visual basic",
    "fs": "f#", "ex": "elixir", "exs": "elixir", "clj": "clojure", "r": "r", "pl": "perl",
}
_JS_EXTENSIONS = (".ts", ".tsx", ".js", ".jsx", ".mjs", ".cjs")
# Um import de TypeScript e JavaScript que não é caminho relativo vai para a aresta com este prefixo, com o texto escrito.
ALIAS_PREFIX = "ts:"
_MAX_SPECIFIER = 256
_STDLIB = frozenset(getattr(sys, "stdlib_module_names", ()))

# Texto e comentário saem antes de procurar nomes: "class Pedido" numa string não é dependência. A alternativa de string vem
# junto para um // dentro de uma URL não virar comentário.
_C_LIKE = re.compile(
    r'"""[\s\S]*?"""|@"(?:""|[^"])*"|"(?:\\.|[^"\\\n])*"|\'(?:\\.|[^\'\\\n])*\'|`(?:\\.|[^`\\])*`|//[^\n]*|/\*[\s\S]*?\*/'
)
# As strings do arquivo viram um número entre aspas antes de procurar imports: um "import x from './y'" escrito dentro de um
# texto não é import, e o caminho de verdade é lido da lista pelo número.
_JS_FROM = re.compile(r'\b(?:import|export)\b[^;"]*?\bfrom\s*"(\d+)"')
_JS_BARE = re.compile(r'\bimport\s*"(\d+)"')
_JS_CALL = re.compile(r'\b(?:import|require)\s*\(\s*"(\d+)"\s*\)')
_CS_NAMESPACE = re.compile(r"^\s*namespace\s+([\w.]+)", re.MULTILINE)
_CS_USING = re.compile(r"^\s*(global\s+)?using\s+(static\s+)?(?:(\w+)\s*=\s*)?([\w.]+)\s*;", re.MULTILINE)
_CS_TYPE = re.compile(r"\b(?:class|record(?:\s+struct|\s+class)?|interface|struct|enum)\s+([A-Z]\w*)")
# Os membros de um enum são nomes soltos em maiúscula, iguais a um tipo para quem só lê o texto.
_CS_ENUM = re.compile(r"\benum\s+\w+[^{;]*\{[^}]*\}")
# Chamada sem dono na frente é método do próprio arquivo ou herdado; com ``new`` é um tipo sendo criado.
_CS_CALL = re.compile(r"(?<!new )(?<![\w.])[A-Z]\w*\s*(?:<[^>()]*>)?\s*\(")
# ``Tipo Nome`` seguido de chave, ponto e vírgula, seta, igual, vírgula ou parêntese declara Nome (propriedade, campo, parâmetro).
_CS_DECLARED = re.compile(r"(\b[A-Za-z_]\w*|[>\]?])(\s+)[A-Z]\w*(?=\s*(?:\{|;|=>|=(?!=)|,|\)))")
_CS_NOT_A_TYPE = frozenset({
    "new", "return", "is", "as", "throw", "case", "in", "out", "ref", "await", "not", "and", "or", "when", "where", "else",
    "static", "readonly", "public", "private", "protected", "internal", "const", "params", "operator", "implicit", "explicit",
    "typeof", "nameof", "class", "struct", "record", "interface", "enum", "delegate", "event", "sealed", "abstract", "partial",
    "virtual", "override", "async", "required", "file", "unsafe", "yield", "goto", "default",
})
# Um tipo aparece solto no código; o que vem depois de um ponto é membro de alguém, e o que vem antes de "=" é propriedade.
_CS_NAME = re.compile(r"(?<![\w.])([A-Z][A-Za-z0-9_]*)\b(?!\s*=(?![=>]))")
# ``Pasta.Tipo.Membro``: o tipo vem no meio de um nome escrito com parte do namespace. O último pedaço é o membro.
_CS_CHAIN = re.compile(r"(?<![\w.])[A-Z]\w*(?:\.[A-Z]\w*)+")
# Um ``global using`` vale para o projeto inteiro: o arquivo oferece ``csglobal:<namespace>`` e quem liga é a consulta (``knowledge.csproject``).
GLOBAL_USING_PREFIX = "csglobal:"
# ``Namespace.Tipo`` escrito por inteiro prova o tipo sem ``using``: o arquivo do tipo oferece ``csq:<namespace>.<Tipo>`` e quem cita procura o mesmo texto.
QUALIFIED_PREFIX = "csq:"
# ``recv.Metodo()`` com o tipo do ``recv`` declarado no próprio arquivo procura ``csx:<Tipo>.<Metodo>``, e a classe estática que declara
# ``Metodo(this Tipo x)`` o oferece: o tipo do receptor é o que separa a extensão de um método de instância com o mesmo nome.
EXTENSION_PREFIX = "csx:"
# Raízes de namespace que não são do projeto: citá-las por inteiro nunca aponta para um tipo dele.
_CS_FOREIGN_ROOTS = frozenset({"System", "Microsoft"})
_CS_EXTENSION = re.compile(
    r"\bstatic\s+[^;{}=]*?\b(\w+)\s*(<[^<>()]*>)?\s*\(\s*(?:\[[^\]]*\]\s*)?this\s+(?:(?:ref|in)\s+)*([\w.]+)"
    r"\s*(?:<[^()]*?>)?\s*[?]?\s*(?:\[\s*\]\s*)?\w+"
)
_CS_RECEIVER_CALL = re.compile(r"(?<![\w.])([a-z_]\w*)\s*\.\s*([A-Z]\w*)\s*(?:<[^<>()]*>)?\s*\(")
_CS_NOT_A_RECEIVER_TYPE = _CS_NOT_A_TYPE | frozenset({
    "var", "dynamic", "void", "using", "foreach", "for", "if", "while", "switch", "lock", "catch", "from", "let", "select", "base", "this",
})
# O mesmo tipo escrito de dois jeitos (``String`` e ``string``) é um só.
_CS_TYPE_ALIASES = {
    "String": "string", "Int32": "int", "Int64": "long", "Int16": "short", "Boolean": "bool", "Object": "object", "Decimal": "decimal",
    "Double": "double", "Single": "float", "Byte": "byte", "Char": "char", "UInt32": "uint", "UInt64": "ulong",
}
_JVM_PACKAGE = re.compile(r"^\s*package\s+([\w.]+)", re.MULTILINE)
_JVM_IMPORT = re.compile(r"^\s*import\s+(?:static\s+)?([\w.]+)(?:\s+as\s+\w+)?\s*;?\s*$", re.MULTILINE)
_JVM_TYPE = re.compile(r"\b(?:class|interface|enum|record|object)\s+([A-Z]\w*)")
_NEWLINE = re.compile(r"\n")
_TEST_AFFIX = re.compile(r"^(?:test_)?(?P<stem>.+?)(?:_test|\.test|\.spec|Tests?|Spec)?$")


@dataclass(frozen=True)
class DeclaredNode:
    """Um nó que o arquivo declara além dele mesmo e dos tipos (um ponto de entrada). A aresta do arquivo com a mesma ``key`` aponta para ele."""

    kind: str
    key: str
    name: str
    line: int


@dataclass
class Relations:
    provides: list[tuple[str, str]] = field(default_factory=list)
    edges: list[tuple[str, str]] = field(default_factory=list)
    scopes: list[str] = field(default_factory=list)
    # Metadados de cada aresta ``(tipo, chave)``, fora da igualdade: o mapa é o mesmo com ou sem eles. ``lines`` é o trecho
    # ``(linha inicial, linha final)`` da primeira ocorrência, só onde o extrator o conhece; ``origins`` são os extratores
    # (``nome@versão``) que produziram a aresta, preenchidos por ``knowledge.extract.extract``.
    lines: dict[tuple[str, str], tuple[int, int]] = field(default_factory=dict, compare=False)
    origins: dict[tuple[str, str], list[str]] = field(default_factory=dict, compare=False)
    # Quantas arestas distintas o corte de ``MAX_EDGES`` tirou. Fora da igualdade pelo mesmo motivo: o conjunto de arestas é o mesmo.
    dropped: int = field(default=0, compare=False)
    # Tamanho e complexidade do arquivo, de ``knowledge.extract.quality``. Fora da igualdade: não é relação, e o mapa é o mesmo com ou sem ela.
    metrics: FileMetrics | None = field(default=None, compare=False)
    # Os nós declarados e o que o leitor de superfície tirou do arquivo, de ``knowledge.extract.entry_points``. Fora da igualdade: as arestas já dizem o que foi declarado.
    nodes: list[DeclaredNode] = field(default_factory=list, compare=False)
    surface: FileSurface | None = field(default=None, compare=False)
    # As chamadas externas que o leitor de bordas tirou do arquivo, de ``knowledge.extract.external_calls``. Fora da igualdade pelo mesmo motivo.
    external: FileCalls | None = field(default=None, compare=False)


def mark(relations: Relations, kind: str, target: str, start: int, end: int | None = None) -> None:
    """Guarda onde a aresta aparece no texto; a ocorrência mais acima vale, seja qual for a ordem em que o extrator as acha."""
    span = (start, start if end is None else end)
    key = (kind, target)
    if key not in relations.lines or span < relations.lines[key]:
        relations.lines[key] = span


def line_of(text: str, lost: list[tuple[int, int]] | None = None):
    """
    Uma função que devolve a linha (a partir de 1) de um deslocamento de ``text``. Quando ``text`` é o texto mascarado de uma linguagem,
    comentários e strings de várias linhas viraram uma linha só, e ``lost`` diz onde: ``(deslocamento no mascarado, quebras perdidas)``.
    """
    starts = [0] + [match.end() for match in _NEWLINE.finditer(text)]
    if not lost:
        return lambda offset: bisect_right(starts, offset)
    where = [offset for offset, _ in lost]
    prefix = [0]
    for _, breaks in lost:
        prefix.append(prefix[-1] + breaks)
    return lambda offset: bisect_right(starts, offset) + prefix[bisect_left(where, offset)]


def extract(path: str, text: str) -> Relations:
    language = language_of(path)
    relations = Relations()
    if language == "json":
        # Um JSON é importado com a extensão escrita.
        relations.provides.append((f"path:{path}", ""))
        return relations
    if language not in _CODE:
        return relations
    if language == "python":
        _python(path, text, relations)
    elif language in {"typescript", "javascript"}:
        _javascript(path, text, relations)
    elif language == "csharp":
        _csharp(text, relations)
    else:
        _jvm(text, relations)
    convention(path, relations)
    relations.provides = list(dict.fromkeys(relations.provides))
    distinct = list(dict.fromkeys(relations.edges))
    relations.dropped = max(0, len(distinct) - MAX_EDGES)
    relations.edges = distinct[:MAX_EDGES]
    relations.scopes = list(dict.fromkeys(relations.scopes))
    return relations


def test_stem(path: str) -> str:
    """O nome do arquivo sem a marca de teste, em minúsculas: ``FooTests.cs``, ``foo.test.tsx`` e ``test_foo.py`` dão ``foo``."""
    name = path.rsplit("/", 1)[-1]
    name = name.rsplit(".", 1)[0] if "." in name else name
    match = _TEST_AFFIX.match(name)
    return (match.group("stem") if match else name).lower()


def convention(path: str, relations: Relations) -> None:
    """A convenção de nome que liga o teste ao arquivo testado; vale para qualquer linguagem."""
    if is_test_path(path):
        relations.edges.append((TESTS, f"name:{test_stem(path)}"))
    else:
        relations.provides.append((f"name:{_without_extension(path).rsplit('/', 1)[-1].lower()}", ""))


def _without_extension(path: str) -> str:
    head, _, name = path.rpartition("/")
    name = name.rsplit(".", 1)[0] if "." in name else name
    return f"{head}/{name}" if head else name


def _python(path: str, text: str, relations: Relations) -> None:
    plain = _without_extension(path)
    parts = plain.split("/")
    package = parts[-1] == "__init__"
    if package:
        parts = parts[:-1]
        relations.provides.append((f"path:{'/'.join(parts)}", ""))
    else:
        relations.provides.append((f"path:{plain}", ""))
    for size in range(1, min(len(parts), _PY_SUFFIXES) + 1):
        relations.provides.append((f"py:{'.'.join(parts[-size:])}", ""))

    try:
        tree = ast.parse(text)
    except (SyntaxError, ValueError, RecursionError):
        return
    folder = posixpath.dirname(path)
    for node in ast.walk(tree):
        if not isinstance(node, (ast.Import, ast.ImportFrom)):
            continue
        before = len(relations.edges)
        if isinstance(node, ast.Import):
            for alias in node.names:
                _python_absolute(alias.name, relations)
        elif isinstance(node, ast.ImportFrom):
            names = [alias.name for alias in node.names if alias.name != "*"]
            if node.level:
                base = folder
                for _ in range(node.level - 1):
                    base = posixpath.dirname(base)
                base = posixpath.join(base, *node.module.split(".")) if node.module else base
                if node.module:
                    relations.edges.append((IMPORTS, f"path:{base}"))
                # ``from . import x`` importa o módulo x; ``from .m import x`` pode importar o módulo m/x ou um nome de m.
                relations.edges.extend((IMPORTS, f"path:{posixpath.join(base, name)}") for name in names)
            elif node.module:
                _python_absolute(node.module, relations)
                for name in names:
                    _python_absolute(f"{node.module}.{name}", relations)
        for kind, target in relations.edges[before:]:
            mark(relations, kind, target, node.lineno, getattr(node, "end_lineno", None))


def _python_absolute(module: str, relations: Relations) -> None:
    if module.split(".", 1)[0] not in _STDLIB:
        relations.edges.append((IMPORTS, f"py:{module}"))


def _javascript(path: str, text: str, relations: Relations) -> None:
    plain = _without_extension(path)
    relations.provides.append((f"path:{plain}", ""))
    if plain.rsplit("/", 1)[-1] == "index" and "/" in plain:
        relations.provides.append((f"path:{plain.rsplit('/', 1)[0]}", ""))

    literals: list[str] = []
    offsets: list[int] = []

    def numbered(match: re.Match) -> str:
        found = match.group(0)
        if found.startswith("/"):
            return " "
        literals.append(found[1:-1])
        offsets.append(match.start())
        return f'"{len(literals) - 1}"'

    code = _C_LIKE.sub(numbered, text)
    line_at = line_of(text)
    folder = posixpath.dirname(path)
    for pattern in (_JS_FROM, _JS_BARE, _JS_CALL):
        for match in pattern.finditer(code):
            specifier = literals[int(match.group(1))]
            target = _specifier(folder, specifier)
            if target:
                relations.edges.append((IMPORTS, f"path:{target}"))
                mark(relations, IMPORTS, f"path:{target}", line_at(offsets[int(match.group(1))]))
            elif _is_bare(specifier) and _without_query(specifier):
                alias = f"{ALIAS_PREFIX}{_without_query(specifier)}"
                relations.edges.append((IMPORTS, alias))
                mark(relations, IMPORTS, alias, line_at(offsets[int(match.group(1))]))


def _is_bare(specifier: str) -> bool:
    """O que não é caminho relativo nem endereço: pacote npm ou alias. Qual dos dois só se sabe com o tsconfig, na consulta."""
    return (
        0 < len(specifier) <= _MAX_SPECIFIER
        and specifier[0] not in "./"
        and ":" not in specifier
        and not any(char.isspace() for char in specifier)
    )


def _without_query(specifier: str) -> str:
    """``@/icons/logo.svg?react`` é o arquivo antes do ``?``. O ``#`` não sai: ``#lib/x`` é import de subcaminho do Node."""
    return specifier.split("?", 1)[0]


def _specifier(folder: str, specifier: str) -> str | None:
    if not (specifier.startswith(("./", "../")) or specifier in {".", ".."}):
        return None
    target = posixpath.normpath(posixpath.join(folder, specifier))
    if target.startswith(".."):
        return None
    return without_js_extension(target)


def without_js_extension(target: str) -> str:
    lowered = target.lower()
    for extension in _JS_EXTENSIONS:
        if lowered.endswith(extension):
            return target[: -len(extension)]
    return target


def _csharp(text: str, relations: Relations) -> None:
    # As quebras de linha que o mascaramento engole (comentário de bloco, string literal de várias linhas) ficam anotadas para dar a linha.
    lost: list[tuple[int, int]] = []
    shift = 0

    def mask(match: re.Match) -> str:
        nonlocal shift
        found = match.group(0)
        masked = " " if found.startswith("/") else '""'
        if "\n" in found:
            lost.append((match.start() - shift, found.count("\n")))
        shift += len(found) - len(masked)
        return masked

    code = _C_LIKE.sub(mask, text)
    namespaces = _CS_NAMESPACE.findall(code)
    for namespace in namespaces:
        parts = namespace.split(".")
        relations.scopes.extend(".".join(parts[:size]) for size in range(len(parts), 0, -1))
    statics: dict[str, str] = {}
    qualified: list[str] = []
    for glob, static, alias, name in _CS_USING.findall(code):
        if alias:
            # ``using Dto = A.B.Tipo`` cita o tipo por inteiro.
            if "." in name:
                qualified.append(name)
            continue
        if static and "." in name:
            # ``using static A.B.Tipo`` é uso do tipo: os membros dele passam a ser chamados sem o nome na frente.
            namespace, _, owner = name.rpartition(".")
            relations.scopes.append(namespace)
            relations.edges.append((USES, f"cs:{owner}"))
            statics[owner] = name
        else:
            relations.scopes.append(name)
            if glob and not static:
                relations.provides.append((f"{GLOBAL_USING_PREFIX}{name}", ""))
    # Sem namespace escrito, o arquivo está no global, que todo arquivo enxerga.
    relations.scopes.append("")

    body = _CS_USING.sub(" ", _CS_NAMESPACE.sub(" ", code))
    declared = set(_CS_TYPE.findall(body))
    owner = namespaces[0] if namespaces else ""
    relations.provides.extend((f"cs:{name}", owner) for name in declared)
    if owner:
        relations.provides.extend((f"{QUALIFIED_PREFIX}{owner}.{name}", "") for name in sorted(declared))
    relations.provides.extend(_csharp_extensions(body, owner))
    receivers = _csharp_receivers(code, declared)
    body = _CS_CALL.sub("(", _CS_ENUM.sub(" ", body))
    body = _CS_DECLARED.sub(lambda match: match.group(0) if match.group(1) in _CS_NOT_A_TYPE else match.group(1) + match.group(2), body)
    chains = _CS_CHAIN.findall(body)
    names = _CS_NAME.findall(body) + [part for chain in chains for part in chain.split(".")[1:-1]]
    relations.edges.extend((USES, f"cs:{name}") for name in dict.fromkeys(names) if len(name) > 1 and name not in declared)
    qualified.extend(_qualified_prefixes(chains, declared))
    # Depois dos tipos citados por nome: o corte de ``MAX_EDGES`` tira primeiro o que é menos certo.
    relations.edges.extend((USES, f"{QUALIFIED_PREFIX}{name}") for name in dict.fromkeys(qualified))
    relations.edges.extend((USES, f"{EXTENSION_PREFIX}{key}") for key in receivers)
    _csharp_lines(code, lost, statics, {f"{EXTENSION_PREFIX}{key}": offset for key, offset in receivers.items()}, relations)


def _qualified_prefixes(chains: list[str], declared: set[str]) -> list[str]:
    """
    ``A.B.Tipo.Membro`` pode ser o tipo ``Tipo`` do namespace ``A.B`` (ou ``B`` de ``A``): cada prefixo de dois a todos os pedaços é um candidato,
    e a consulta fica com o que algum arquivo declara. Cadeia de dois pedaços (``Path.Combine``) é quase sempre membro estático, e o
    que começa por ``System`` ou por um tipo do próprio arquivo não é namespace do projeto.
    """
    found: list[str] = []
    for chain in chains:
        parts = chain.split(".")
        if len(parts) < 3 or parts[0] in _CS_FOREIGN_ROOTS or parts[0] in declared:
            continue
        found.extend(".".join(parts[:size]) for size in range(2, len(parts) + 1))
    return found


def _csharp_extensions(body: str, owner: str) -> list[tuple[str, str]]:
    """``static R Metodo(this Tipo x)``: a classe estática oferece ``csx:Tipo.Metodo`` no namespace do arquivo."""
    if not re.search(r"\(\s*(?:\[[^\]]*\]\s*)?this\s", body):
        return []
    found = []
    for method, generics, receiver in _CS_EXTENSION.findall(body):
        parameters = {part.strip() for part in generics.strip("<>").split(",")} if generics else set()
        kind = receiver.rsplit(".", 1)[-1]
        if kind not in parameters:
            found.append((f"{EXTENSION_PREFIX}{_CS_TYPE_ALIASES.get(kind, kind)}.{method}", owner))
    return found


def _csharp_receivers(code: str, declared: set[str]) -> dict[str, int]:
    """
    As chamadas ``recv.Metodo(`` cujo ``recv`` tem o tipo escrito neste arquivo (parâmetro, campo ou variável local com o tipo, nunca
    ``var``), como ``Tipo.Metodo`` e o deslocamento da primeira. Um nome com dois tipos no arquivo (variáveis de métodos diferentes) não
    prova nenhum. A declaração só é procurada para os receptores que aparecem numa chamada: é o que mantém o custo baixo.
    """
    calls: dict[tuple[str, str], int] = {}
    for match in _CS_RECEIVER_CALL.finditer(code):
        calls.setdefault((match.group(1), match.group(2)), match.start())
    if not calls:
        return {}
    types: dict[str, set[str]] = {}
    for name in {receiver for receiver, _ in calls}:
        size = len(name)
        position = code.find(name)
        while position >= 0:
            end = position + size
            before = code[position - 1] if position else " "
            if not (before.isalnum() or before in "_.@") and not (end < len(code) and (code[end].isalnum() or code[end] == "_")):
                tail = code[end : end + 6].lstrip()
                declares = tail[:1] in (";", ",", ")") or (tail[:1] == "=" and tail[1:2] != "=") or (tail[:2] == "in" and not tail[2:3].isalnum())
                kind = _type_before(code, position) if declares else None
                if kind and kind not in _CS_NOT_A_RECEIVER_TYPE and (kind[0].isupper() or kind in _CS_TYPE_ALIASES.values()):
                    types.setdefault(name, set()).add(_CS_TYPE_ALIASES.get(kind, kind))
            position = code.find(name, end)
    found: dict[str, int] = {}
    for (receiver, method), offset in calls.items():
        kinds = types.get(receiver)
        if kinds and len(kinds) == 1:
            kind = next(iter(kinds))
            if kind not in declared:
                found.setdefault(f"{kind}.{method}", offset)
    return found


def _type_before(code: str, end: int) -> str | None:
    """O nome do tipo escrito logo antes de um identificador (``Tipo<A, B>? [] nome``), sem os genéricos, ou ``None``."""
    position = end
    while position > 0 and code[position - 1] in " \t\r\n":
        position -= 1
    if position == end:
        return None
    if code[position - 1] == "]":
        position = code.rfind("[", max(0, position - 12), position)
        if position < 0:
            return None
        while position > 0 and code[position - 1] in " \t":
            position -= 1
    if position > 0 and code[position - 1] == "?":
        position -= 1
    if position > 0 and code[position - 1] == ">":
        depth = 0
        limit = max(0, position - 200)
        while position > limit:
            position -= 1
            if code[position] == ">":
                depth += 1
            elif code[position] == "<":
                depth -= 1
                if depth == 0:
                    break
            elif code[position] in ";{}":
                return None
        else:
            return None
        while position > 0 and code[position - 1] in " \t":
            position -= 1
    start = position
    while start > 0 and (code[start - 1].isalnum() or code[start - 1] == "_"):
        start -= 1
    if start == position or (start > 0 and code[start - 1] in ".@"):
        return None
    return code[start:position]


def _csharp_lines(code: str, lost: list[tuple[int, int]], statics: dict[str, str], calls: dict[str, int], relations: Relations) -> None:
    """
    ``using static`` na linha do ``using``; o uso de um tipo por nome, na primeira linha em que ele aparece solto no código; o nome
    qualificado, onde ele é escrito por inteiro; a extensão, na primeira chamada no receptor (``calls``).
    """
    wanted = [target for kind, target in relations.edges if kind == USES]
    if not wanted:
        return
    line_at = line_of(code, lost)
    for target in wanted:
        if target.startswith(QUALIFIED_PREFIX):
            offset = _first_text(code, target[len(QUALIFIED_PREFIX):])
            if offset is not None:
                mark(relations, USES, target, line_at(offset))
            continue
        if target.startswith(EXTENSION_PREFIX):
            mark(relations, USES, target, line_at(calls[target]))
            continue
        name = target[3:]
        offset = _first_use(code, name)
        if offset is not None:
            mark(relations, USES, target, line_at(offset))
        if name in statics:
            found = re.search(rf"\busing\s+static\s+{re.escape(statics[name])}\s*;", code)
            if found:
                mark(relations, USES, target, line_at(found.start()))


def _first_text(code: str, text: str) -> int | None:
    """Onde um nome qualificado aparece primeiro: inteiro, sem letra ou ponto antes nem letra depois."""
    size = len(text)
    position = code.find(text)
    while position >= 0:
        before = code[position - 1] if position else " "
        end = position + size
        after = code[end] if end < len(code) else " "
        if not (before.isalnum() or before in "_.") and not (after.isalnum() or after == "_"):
            return position
        position = code.find(text, position + 1)
    return None


def _first_use(code: str, name: str) -> int | None:
    """
    Onde o tipo aparece primeiro: solto no código, e não depois de um ponto (membro de alguém) nem numa linha de ``using`` ou de
    ``namespace`` (a extração também as tira). Sem nenhum uso solto, vale o primeiro depois de um ponto: é o tipo escrito no meio de um nome
    qualificado. ``str.find`` percorre o arquivo em C, o que é bem mais barato do que olhar todos os nomes em maiúscula do texto.
    """
    member: int | None = None
    size = len(name)
    position = code.find(name)
    while position >= 0:
        end = position + size
        before = code[position - 1] if position else " "
        if not (end < len(code) and (code[end].isalnum() or code[end] == "_")) and not (before.isalnum() or before == "_"):
            start = code.rfind("\n", 0, position) + 1
            directive = _CS_USING.match(code, start) or _CS_NAMESPACE.match(code, start)
            if not (directive and directive.end() > position):
                if before != ".":
                    return position
                if member is None:
                    member = position
        position = code.find(name, position + 1)
    return member


def _jvm(text: str, relations: Relations) -> None:
    code = _C_LIKE.sub(lambda match: " " if match.group(0).startswith("/") else '""', text)
    package = _JVM_PACKAGE.search(code)
    prefix = f"{package.group(1)}." if package else ""
    relations.provides.extend((f"jvm:{prefix}{name}", "") for name in dict.fromkeys(_JVM_TYPE.findall(code)))
    relations.edges.extend((IMPORTS, f"jvm:{name}") for name in _JVM_IMPORT.findall(code))
    if relations.edges:
        # No texto original: a linha ``import`` só pode ser outra coisa dentro de um comentário de bloco que a comece assim, e aí a extração
        # também a leria como aresta.
        line_at = line_of(text)
        for match in _JVM_IMPORT.finditer(text):
            mark(relations, IMPORTS, f"jvm:{match.group(1)}", line_at(match.start(1)))
