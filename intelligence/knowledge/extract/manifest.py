"""A camada dos manifestos de projeto: o que ``.csproj``, ``package.json``, ``pubspec.yaml``, ``pyproject.toml``, ``setup.cfg`` e
``pnpm-workspace.yaml`` declaram, para o índice dar a cada arquivo o módulo do projeto dele (``knowledge.modules``).

O extrator lê um arquivo só, e o módulo de um arquivo de código depende do manifesto que está acima dele. Então o manifesto oferece o
que declara, e quem atribui o módulo é ``knowledge.modules``, no índice, com o manifesto mais próximo. É o desenho do ``tsconfig`` e do
``dart-package``: indexar o manifesto depois, ou editá-lo, muda o módulo dos outros arquivos sem reindexá-los.

Chaves, as duas com o nome do dado no ``scope`` e nada que dependa de outro arquivo:

- ``manifest:module``: o nome do projeto. ``.csproj``: o ``AssemblyName`` quando é um nome simples (letras, dígitos, ponto, hífen e
  sublinhado), senão o nome do arquivo sem a extensão; ``package.json``: ``name``; ``pubspec.yaml``: ``name``; ``pyproject.toml``:
  ``project.name``, ou ``tool.poetry.name``; ``setup.cfg``: ``metadata.name``. Sem nome (um ``package.json`` só com ``type``), nenhuma chave:
  o arquivo não é fronteira de módulo.
- ``manifest:workspace``: um padrão de pasta de workspace (``packages/*``), da pasta do manifesto, vindo de ``workspaces`` do
  ``package.json`` e de ``packages`` do ``pnpm-workspace.yaml``. Um ``package.json`` dentro de um workspace que nenhum padrão alcança não
  é um pacote do workspace (um exemplo ou dado de teste), e não vira módulo.

Fora do alcance, de propósito: soluções (``.sln`` e ``.slnx``, que listam projetos já cobertos pelos ``.csproj``), ``Directory.Build.props``,
``Cargo.toml``, ``pom.xml`` e ``build.gradle``. Manifesto ilegível não derruba nada: sem nome legível, o arquivo não oferece módulo e quem
estava sob ele cai no manifesto de cima, ou na regra de pasta.
"""

from __future__ import annotations

import json
import posixpath
import re

from knowledge.structure import Relations

MODULE = "manifest:module"
WORKSPACE = "manifest:workspace"
# Uma faixa de chaves, para a consulta ler tudo o que os manifestos oferecem de uma vez (``;`` vem logo depois de ``:``).
KEY_FROM, KEY_TO = "manifest:", "manifest;"

# Um workspace com milhares de padrões é gerado ou é engano.
MAX_PATTERNS = 100
MAX_NAME = 100

# Em ordem de precedência quando uma pasta tem mais de um manifesto: o projeto de .NET, o pacote, e por fim os de Dart e Python.
KIND_ORDER = ("csproj", "package.json", "pubspec.yaml", "pyproject.toml", "setup.cfg")
_WORKSPACE_ONLY = "pnpm-workspace.yaml"

_ASSEMBLY_NAME = re.compile(r"<AssemblyName>\s*([^<>\s]+)\s*</AssemblyName>")
_SIMPLE_NAME = re.compile(r"^[A-Za-z0-9_][A-Za-z0-9_.\-]*$")
_PUBSPEC_NAME = re.compile(r"^name\s*:\s*[\"']?([A-Za-z_]\w*)[\"']?\s*(?:#.*)?$", re.MULTILINE)
_SECTION = re.compile(r"^\s*\[([^\[\]]+)\]\s*(?:#.*)?$")
_ASSIGN = re.compile(r"""^\s*name\s*[=:]\s*(?:"([^"]*)"|'([^']*)'|([^\s#"']+))\s*(?:#.*)?$""")
_YAML_KEY = re.compile(r"^[^\s#-]")
_YAML_ITEM = re.compile(r"""^\s*-\s*(?:"([^"]*)"|'([^']*)'|([^\s#"']+))\s*(?:#.*)?$""")


def kind_of(path: str) -> str | None:
    """Que manifesto é o arquivo (um item de ``KIND_ORDER``, ou ``pnpm-workspace.yaml``), ou ``None`` se não é."""
    name = path.rsplit("/", 1)[-1]
    if name.lower().endswith(".csproj") and len(name) > len(".csproj"):
        return "csproj"
    if name in KIND_ORDER or name == _WORKSPACE_ONLY:
        return name
    return None


def is_manifest(path: str) -> bool:
    return kind_of(path) is not None


def valid_name(name: object) -> str | None:
    """O nome limpo, ou ``None``: vazio, grande demais, com caractere de controle ou ``.`` (que é o módulo da raiz no mapa)."""
    if not isinstance(name, str):
        return None
    name = name.strip()
    if not name or name == "." or len(name) > MAX_NAME or any(ord(char) < 32 or ord(char) == 127 for char in name):
        return None
    return name


def normalize_pattern(pattern: object) -> str | None:
    """Um padrão de workspace como pasta relativa (``./packages/*/`` vira ``packages/*``); ``None`` se não for texto ou sair da pasta."""
    if not isinstance(pattern, str):
        return None
    raw = pattern.strip()
    negated = raw.startswith("!")
    raw = raw.lstrip("!").strip().replace("\\", "/")
    body = posixpath.normpath(raw) if raw else ""
    if not body or body == "." or body == ".." or body.startswith(("../", "/")) or len(body) > 200:
        return None
    return f"!{body}" if negated else body


class ManifestExtractor:
    name = "manifest"
    version = 1
    # O ``.csproj``, o ``.toml`` e o ``.cfg`` são "text" para o índice; a camada só olha os nomes de manifesto e devolve vazio para o resto.
    languages = frozenset({"json", "yaml", "text"})

    def extract(self, path: str, text: str) -> Relations:
        relations = Relations()
        kind = kind_of(path)
        if kind is None:
            return relations
        text = text.lstrip("\ufeff")
        name: str | None = None
        patterns: list[str] = []
        if kind == "csproj":
            name = _csproj_name(path, text)
        elif kind == "package.json":
            name, patterns = _package_json(text)
        elif kind == "pubspec.yaml":
            found = _PUBSPEC_NAME.search(text)
            name = valid_name(found.group(1)) if found else None
        elif kind == "pyproject.toml":
            name = _section_name(text, ("project", "tool.poetry"))
        elif kind == "setup.cfg":
            name = _section_name(text, ("metadata",))
        elif kind == _WORKSPACE_ONLY:
            patterns = _yaml_list(text, "packages")
        if name:
            relations.provides.append((MODULE, name))
        relations.provides.extend((WORKSPACE, pattern) for pattern in patterns[:MAX_PATTERNS])
        relations.provides = list(dict.fromkeys(relations.provides))
        return relations


def _csproj_name(path: str, text: str) -> str | None:
    found = _ASSEMBLY_NAME.search(text)
    if found and _SIMPLE_NAME.match(found.group(1)):
        return valid_name(found.group(1))
    stem = path.rsplit("/", 1)[-1]
    return valid_name(stem[: -len(".csproj")])


def _package_json(text: str) -> tuple[str | None, list[str]]:
    try:
        document = json.loads(text)
    except (ValueError, RecursionError):
        return None, []
    if not isinstance(document, dict):
        return None, []
    workspaces = document.get("workspaces")
    if isinstance(workspaces, dict):
        workspaces = workspaces.get("packages")
    found = [normalize_pattern(item) for item in workspaces] if isinstance(workspaces, list) else []
    return valid_name(document.get("name")), [pattern for pattern in found if pattern]


def _section_name(text: str, sections: tuple[str, ...]) -> str | None:
    """O ``name = ...`` da primeira seção, na ordem de ``sections``, que o tem. Basta para o TOML e o INI de um manifesto, sem biblioteca."""
    found: dict[str, str] = {}
    current = ""
    for line in text.splitlines():
        header = _SECTION.match(line)
        if header:
            current = header.group(1).strip()
            continue
        if current in sections and current not in found:
            assign = _ASSIGN.match(line)
            if assign:
                found[current] = next(group for group in assign.groups() if group is not None)
    for section in sections:
        name = valid_name(found.get(section))
        if name:
            return name
    return None


def _yaml_list(text: str, key: str) -> list[str]:
    """Os itens de ``key:`` quando é uma lista de uma linha por item (a forma do ``pnpm-workspace.yaml``)."""
    items: list[str] = []
    inside = False
    for line in text.splitlines():
        if not line.strip() or line.lstrip().startswith("#"):
            continue
        if _YAML_KEY.match(line):
            inside = line.split(":", 1)[0].strip() == key
            continue
        if inside:
            item = _YAML_ITEM.match(line)
            if item:
                pattern = normalize_pattern(next(group for group in item.groups() if group is not None))
                if pattern:
                    items.append(pattern)
    return items
