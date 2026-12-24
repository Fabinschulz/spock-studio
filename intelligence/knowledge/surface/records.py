"""Os registros do leitor de superfície: o que um arquivo declara (``Declaration``, ``FileSurface``) e o que sai depois de resolvido (``SurfaceItem``)."""

from __future__ import annotations

from dataclasses import asdict, dataclass, field

PAGE = "page"
REDIRECT = "redirect"
LAYOUT = "layout"
ENDPOINT = "endpoint"

SCAN_ACK = "ai.surface.scan.ack.v1"
ORIGIN_CODE = "code"
REACT_ROUTER = "react-router"
ASPNET_MINIMAL = "aspnet-minimal"
ASPNET_CONTROLLER = "aspnet-controller"
NEXT_APP = "nextjs-app"
NEXT_PAGES = "nextjs-pages"
FLUTTER_NAVIGATOR = "flutter-navigator"
GO_ROUTER = "go-router"
GETX = "getx"
AUTO_ROUTE = "auto-route"
# O caminho do filho continua o do pai mesmo começando com ``/`` (``MapGroup`` do ASP.NET já chega pronto; aqui é o ``children`` do GetX).
APPENDS = frozenset({GETX})
# A rota destes vem do caminho do arquivo, e só o projeto diz se a pasta é de rotas: nada que um arquivo sozinho escreva a declara.
BY_FILE = frozenset({NEXT_APP, NEXT_PAGES})
# O destino de um redirecionamento sem ``/`` na frente é relativo à rota de fora (``RedirectRoute`` dentro de ``children``).
RELATIVE_TARGET = frozenset({AUTO_ROUTE})

# Um arquivo gerado ou empacotado não tem rota escrita à mão.
MAX_FILE_BYTES = 1_000_000
# Um pedaço de rota não tem espaço nem passa deste tamanho: uma constante assim (uma mensagem, um texto de tela) fica sem valor, e o
# nome dela conta como desconhecido. É o que impede o índice de guardar os textos do projeto como se fossem caminhos.
MAX_CONSTANT_CHARS = 200
LITERAL = "literal"
CONSTANT = "constant"
# Uma expressão longa não vira uma chave longa: o começo dela, com o número de ordem, já separa as declarações do arquivo.
MAX_KEY_CHARS = 240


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
    # Os nomes das rotas que o ``auto_route`` gera das telas anotadas deste arquivo (``TelaRoute``): é por eles que a rota escrita no roteador
    # chega ao arquivo da tela.
    screens: tuple[str, ...] = ()
