"""Next.js: a rota é o caminho do arquivo dentro de ``app/`` (App Router) ou de ``pages/`` (Pages Router).

Nenhum arquivo sozinho declara a rota: uma pasta ``app/`` ou ``pages/`` só é de rotas num projeto de Next.js. Por isso a rota sai na segunda
fase, da lista de arquivos do projeto, e só debaixo de uma pasta que tem ``next.config.*`` (a raiz do projeto de Next.js): ``<raiz>/app``,
``<raiz>/pages`` e os mesmos dentro de ``<raiz>/src``, que o Next.js ignora quando a pasta existe na raiz. Sem o arquivo de configuração nada
é lido como rota, e quem pergunta fica sabendo pelos pontos cegos (``lookalikes``).

O que o texto de um arquivo acrescenta são os verbos de um ``route.ts`` (``export function GET``), lidos na primeira fase; o resto vem do caminho:

- App Router: ``page`` é tela, ``layout`` é layout e ``route`` é endpoint. Grupo ``(grupo)`` não entra no caminho; segmento dinâmico fica como
  foi escrito (``[id]``, ``[...slug]``, ``[[...slug]]``); pasta privada (``_pasta``) fica fora do roteamento. Os outros arquivos da pasta
  (componente, ``loading``, ``error``, ``not-found``, ``template``) não são rota.
- Pages Router: todo arquivo é tela, menos ``_app``, ``_document`` e ``_error``; ``index`` é a pasta; o que está em ``pages/api`` é endpoint,
  sem verbo (quem decide é o código do handler).

Não lido, e dito por ``unread``: rota paralela (``@slot``) e rota interceptada (``(.)pasta``), que não têm URL própria. Fora do alcance:
``pageExtensions``, ``basePath``, ``rewrites`` e ``redirects`` do ``next.config``, ``middleware`` (ou ``proxy``), Server Actions e os arquivos
de metadados (``sitemap``, ``robots``, imagens).
"""

from __future__ import annotations

import posixpath
import re
from collections.abc import Iterable

from knowledge.chunking import is_test_path
from knowledge.surface.records import ENDPOINT, LAYOUT, NEXT_APP, NEXT_PAGES, PAGE, Declaration, FileSurface, SurfaceItem
from knowledge.surface.source import Source

_CONFIG = re.compile(r"^next\.config\.(?:js|cjs|mjs|ts)$")
_EXTENSIONS = (".tsx", ".ts", ".jsx", ".js")
_APP_FILES = {"page": PAGE, "layout": LAYOUT, "route": ENDPOINT}
_HANDLER_FILE = re.compile(r"^route\.(?:tsx?|jsx?)$")
_VERBS = "GET|HEAD|POST|PUT|DELETE|PATCH|OPTIONS"
_EXPORTED_VERB = re.compile(rf"\bexport\s+(?:async\s+)?(?:function\s*\*?|const|let|var)\s+(?P<verb>{_VERBS})\b")
_EXPORT_LIST = re.compile(r"\bexport\s*\{(?P<names>[^{}]*)\}")
_LISTED_VERB = re.compile(rf"(?:^|,)\s*(?:[\w$]+\s+as\s+)?(?P<verb>{_VERBS})\s*(?=,|$)")
_INTERCEPTED = re.compile(r"^\(\.{1,3}\)")


def is_route_handler(path: str) -> bool:
    """Um ``route.ts`` debaixo de uma pasta ``app``: o único arquivo de rota por arquivo cujo texto diz algo (os verbos)."""
    *folders, name = path.split("/")
    return "app" in folders and _HANDLER_FILE.match(name) is not None


def declare(source: Source, items: list[Declaration]) -> None:
    """Os verbos que o ``route.ts`` exporta, um endpoint cada. O caminho não está aqui: é o do arquivo, e quem o monta é ``linked``."""
    found: dict[str, int] = {}
    for match in _EXPORTED_VERB.finditer(source.masked):
        found.setdefault(match.group("verb"), match.start("verb"))
    for exported in _EXPORT_LIST.finditer(source.masked):
        for match in _LISTED_VERB.finditer(exported.group("names")):
            found.setdefault(match.group("verb"), exported.start("names") + match.start("verb"))
    for verb, position in sorted(found.items(), key=lambda pair: pair[1]):
        line = source.line_of(position)
        items.append(Declaration(kind=ENDPOINT, framework=NEXT_APP, line=line, method=verb, evidence=source.evidence(line)))


def linked(files: Iterable[FileSurface], known: set[str]) -> list[tuple[str, SurfaceItem]]:
    """As rotas por arquivo do projeto, com a chave de cada uma dentro do arquivo dela. Projeto sem ``next.config`` não tem nenhuma."""
    routes = [route for route in _routes(known) if route[3] is not None]
    if not routes:
        return []
    handlers = {found.path: [item for item in found.declarations if item.framework == NEXT_APP] for found in files}
    items: list[tuple[str, SurfaceItem]] = []
    for file, framework, kind, path in routes:
        verbs = (handlers.get(file) if kind == ENDPOINT else None) or [None]
        for verb in verbs:
            method = verb.method if verb is not None else None
            # Sem verbo lido, a evidência é o que declara a rota: o caminho do arquivo.
            item = SurfaceItem(
                kind=kind, framework=framework, path=path, file=file, line=verb.line if verb is not None else 1, method=method,
                evidence=verb.evidence if verb is not None else file,
            )
            items.append((f"{method or kind} {path}", item))
    return items


def unread(known: set[str]) -> list[str]:
    """Os arquivos de rota paralela ou interceptada do projeto: existem, e nenhum leitor os lista."""
    return [file for file, _, _, path in _routes(known) if path is None]


def lookalikes(known: set[str]) -> list[str]:
    """Arquivos com o nome de rota do App Router (``app/.../page.tsx``) sem ``next.config`` acima: não são lidos como rota, e isso precisa ser dito."""
    roots = _roots(known)
    found: list[str] = []
    for path in sorted(known):
        *folders, name = path.split("/")
        if "app" not in folders or not name.endswith(_EXTENSIONS) or name.rsplit(".", 1)[0] not in _APP_FILES or is_test_path(path):
            continue
        folder = "/".join(folders[: folders.index("app")])
        if not any(folder == root or folder == f"{root}/src".lstrip("/") for root in roots):
            found.append(path)
    return found


def _roots(known: set[str]) -> list[str]:
    return sorted(posixpath.dirname(path) for path in known if "next.config." in path and _CONFIG.match(posixpath.basename(path)))


def _routes(known: set[str]) -> list[tuple[str, str, str, str | None]]:
    """``(arquivo, framework, tipo, caminho)`` de cada arquivo de rota; caminho ``None`` é a rota que existe e não é lida (paralela, interceptada)."""
    roots = _roots(known)
    if not roots:
        return []
    candidates = sorted(path for path in known if path.endswith(_EXTENSIONS) and not path.endswith(".d.ts") and not is_test_path(path))
    found: list[tuple[str, str, str, str | None]] = []
    for root in roots:
        base = f"{root}/" if root else ""
        for framework, folder, route_of in ((NEXT_APP, "app", _app_route), (NEXT_PAGES, "pages", _pages_route)):
            for prefix in (f"{base}{folder}/", f"{base}src/{folder}/"):
                inside = [(path, route_of(path[len(prefix):])) for path in candidates if path.startswith(prefix)]
                routes = [(path, framework, *route) for path, route in inside if route is not None]
                if routes:
                    found.extend(routes)
                    # O Next.js ignora ``src/app`` (e ``src/pages``) quando a pasta existe na raiz.
                    break
    return found


def _app_route(relative: str) -> tuple[str, str | None] | None:
    *folders, name = relative.split("/")
    kind = _APP_FILES.get(name.rsplit(".", 1)[0])
    if kind is None or any(folder.startswith("_") for folder in folders):
        return None
    if any(folder.startswith("@") or _INTERCEPTED.match(folder) for folder in folders):
        return kind, None
    return kind, "/" + "/".join(folder for folder in folders if not (folder.startswith("(") and folder.endswith(")")))


def _pages_route(relative: str) -> tuple[str, str | None] | None:
    *folders, name = relative.split("/")
    stem = name.rsplit(".", 1)[0]
    if not folders and stem.startswith("_"):
        return None
    segments = folders if stem == "index" else [*folders, stem]
    return (ENDPOINT if folders[:1] == ["api"] else PAGE), "/" + "/".join(segments)
