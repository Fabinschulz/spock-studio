"""Os registros do leitor de bordas: o que um arquivo escreve (``Call``, ``FileCalls``) e o que sai depois de resolvido (``ExternalCall``)."""

from __future__ import annotations

from dataclasses import dataclass, field

LITERAL = "literal"
CONSTANT = "constant"
# Um pedaço que só existe em execução dentro do texto (``${id}``, ``$id``, ``{id}``): o nome escrito fica, o valor não.
PARAM = "param"

VERBS = ("GET", "POST", "PUT", "DELETE", "PATCH", "HEAD")

# A chamada de uma expressão longa não vira uma chave longa, e o que se mostra de uma expressão não resolvida tem teto.
MAX_KEY_CHARS = 240
MAX_EXPRESSION_CHARS = 200
MAX_PARAM_CHARS = 60
# O mesmo teto e a mesma regra do leitor de superfície: constante com espaço ou longa demais é texto de tela, não pedaço de caminho.
MAX_CONSTANT_CHARS = 200


@dataclass(frozen=True)
class Written:
    """A URL como o código a escreve. ``parts`` são os pedaços, na ordem (``LITERAL`` com o texto, ``CONSTANT`` com o nome, ``PARAM`` com a
    expressão interpolada); ``None`` quando nem os pedaços se sabem (chamada de função, objeto). ``text`` é o que mostrar se não resolver."""

    text: str
    parts: tuple[tuple[str, str], ...] | None = None


@dataclass(frozen=True)
class Call:
    """Uma chamada HTTP como **um arquivo** a escreve, antes de qualquer constante ser resolvida."""

    line: int
    # O nome do método ou da função como foi escrito (``get``, ``remove``, ``fetch``, ``GetFromJsonAsync``).
    called: str
    url: Written
    # O verbo, quando o nome chamado ou o próprio lugar o diz; ``None`` no método de invólucro sem nome de verbo.
    method: str | None = None
    # Quem recebe a chamada (``axiosApi``, ``_api``, ``this.http``); vazio na função solta e na anotação.
    receiver: str = ""
    # A linha onde a URL está escrita, quando não é a da chamada.
    end_line: int = 0
    # Quantas vezes o arquivo escreve a mesma chamada (mesmo verbo e mesma URL escrita).
    sites: int = 1


@dataclass
class FileCalls:
    """O que ``read`` tira de um arquivo: as chamadas dele e as constantes de texto que o leitor de superfície não guarda (as de C#)."""

    path: str
    calls: list[Call] = field(default_factory=list)
    constants: dict[str, str | None] = field(default_factory=dict)
    # Quanto o índice deixou de fora ao gravar o arquivo (``knowledge.extract.external_calls``); a leitura em si nunca corta.
    calls_cut: int = 0


@dataclass(frozen=True)
class ExternalCall:
    """Uma borda resolvida: o verbo, o servidor (só na URL absoluta) e o caminho sem a query, com o que é de execução entre chaves."""

    file: str
    line: int
    end_line: int
    called: str
    receiver: str
    method: str | None
    host: str | None
    path: str | None
    resolved: bool
    # O caminho continua um prefixo que só existe em execução (``base``, como foi escrito): pode estar incompleto.
    partial: bool
    base: str | None
    parameters: int
    expression: str | None
    sites: int
