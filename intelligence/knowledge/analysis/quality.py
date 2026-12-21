"""Os limiares de qualidade e o texto dos sinais ``size`` e ``complexity`` (documento 6, seção 4.2): o que é grande demais, e a frase que diz o que foi visto.

Só decide a partir das contagens de ``knowledge.code_metrics`` (que são do arquivo, gravadas pelo extrator); não lê banco nem disco e não ordena nada: quem cruza o
sinal com os outros e escolhe a faixa é ``attention``. Os números abaixo são limiares de revisão, não defeitos: passar deles diz "olhe aqui", nunca "está errado".
Cada um tem o motivo ao lado, e o conjunto foi conferido contra a distribuição do próprio repositório do Spock (documento 6, seção 7.5).
"""

from __future__ import annotations

from collections.abc import Iterable, Mapping

from knowledge.analysis.blind_spots import BlindSpot
from knowledge.chunking import language_of
from knowledge.code_metrics import LANGUAGES, FileMetrics, Standout
from knowledge.code_metrics import MAX_CHARS as MAX_MEASURED

SIZE = "size"
COMPLEXITY = "complexity"
LANGUAGES_UNCOUNTED = "quality_languages"
GENERATED_LEFT_OUT = "quality_generated"
OVERSIZE = "quality_oversize"
NOT_MEASURED = "quality_not_measured"
APPROXIMATE = "quality_approximate"
DEPENDENCIES = "quality_dependencies"

# Quinhentas linhas de código: o arquivo deixa de caber numa leitura só e quase sempre reúne mais de uma responsabilidade. No Spock fica acima do percentil 99 em C# e
# em TypeScript, então marca poucos arquivos em vez de todo arquivo médio.
FILE_MAX_CODE_LINES = 500
# Cem linhas num método: mais de duas telas. Em C# é raro (percentil 99 do Spock em 93); em TypeScript o componente de tela costuma ser uma função só, e o corte pega os
# maiores.
METHOD_MAX_LINES = 100
# Vinte pontos de decisão (complexidade ciclomática 21): a faixa que a literatura chama de alto risco para testar todos os caminhos. É o percentil 95 do Spock.
METHOD_MAX_BRANCHES = 20
# Cinco níveis de bloco dentro do método: a partir daí a leitura perde o que está aberto. Fica no percentil 95 a 99 do Spock.
METHOD_MAX_DEPTH = 5

RULES = {
    SIZE: (
        f"O arquivo tem {FILE_MAX_CODE_LINES} ou mais linhas de código (sem brancas nem comentários). Contagem por texto, em C#, TypeScript, JavaScript e Python; "
        "arquivo gerado não conta."
    ),
    COMPLEXITY: (
        f"Algum método tem {METHOD_MAX_LINES} ou mais linhas, ou {METHOD_MAX_BRANCHES} ou mais pontos de decisão (if, laço, case, catch, &&, ||, ??, ternário), "
        f"ou {METHOD_MAX_DEPTH} ou mais níveis de bloco aninhados. Contagem por texto, aproximada, não é complexidade ciclomática exata."
    ),
}


APPROXIMATION = BlindSpot(
    APPROXIMATE,
    "Tamanho e complexidade são contagem por texto, sem árvore: corpo de método com => e sem chaves, if ou laço sem chaves (não soma aninhamento), cada braço de switch expression "
    "e acessor get/set com corpo não entram; o ? de tipo anulável colado ao nome não conta como ternário.",
)

# A análise de dependências do C# (``DependencyScanner`` e a fonte OSV) só olha o que o diff acrescentou, só roda a pedido da pessoa porque envia a lista de pacotes a um serviço
# público, e o OSV diz vulnerável, não desatualizado. Trazê-la para cá exigiria uma varredura do projeto inteiro, uma gravação do resultado no índice e rede fora do pedido; a consulta
# de atenção nunca acessa a rede, então fica como ponto cego dito, e a entrega que o resolve está descrita no roadmap.
NO_DEPENDENCY_SIGNAL = BlindSpot(
    DEPENDENCIES,
    "Dependência desatualizada ou vulnerável não é sinal desta versão: a consulta de atenção não acessa a rede, e a análise de composição (OSV) só roda a pedido, sobre o que o diff mudou.",
)


def coverage(files: Iterable[str], measured: Mapping[str, FileMetrics]) -> tuple[BlindSpot, ...]:
    """O que a medida não cobre entre ``files`` (os de código, sem os de teste): linguagem sem contador, arquivo gerado, arquivo grande demais, arquivo sem medida."""
    languages: dict[str, int] = {}
    generated = oversize = pending = 0
    for path in files:
        language = language_of(path)
        found = measured.get(path)
        if language not in LANGUAGES:
            languages[language] = languages.get(language, 0) + 1
        elif found is None:
            pending += 1
        elif found.generated:
            generated += 1
        elif found.methods is None:
            oversize += 1
    spots = []
    if languages:
        names = ", ".join(f"{name}: {count}" for name, count in sorted(languages.items(), key=lambda item: (-item[1], item[0])))
        spots.append(BlindSpot(LANGUAGES_UNCOUNTED, f"Tamanho e complexidade só são contados em C#, TypeScript, JavaScript e Python: não há sinal para {names}."))
    if generated:
        spots.append(BlindSpot(GENERATED_LEFT_OUT, f"{generated} arquivo(s) se declaram gerados (cabeçalho auto-generated, .g.cs, .d.ts) e ficaram fora de tamanho e complexidade."))
    if oversize:
        spots.append(BlindSpot(OVERSIZE, f"{oversize} arquivo(s) passam de {MAX_MEASURED} caracteres e só tiveram as linhas contadas, sem métodos."))
    if pending:
        spots.append(BlindSpot(NOT_MEASURED, f"{pending} arquivo(s) de C#, TypeScript, JavaScript ou Python estão sem medida: o índice é anterior à camada de qualidade e ainda não foi atualizado, ou o Python não compila."))
    return tuple(spots)


def size(found: FileMetrics | None) -> str | None:
    """O fato em texto, quando o arquivo passa do limite de tamanho."""
    if found is None or found.generated or found.code_lines < FILE_MAX_CODE_LINES:
        return None
    methods = f"; {found.methods} métodos" if found.methods else ""
    return f"{found.code_lines} linhas de código (limite {FILE_MAX_CODE_LINES}){methods}"


def complexity(found: FileMetrics | None) -> str | None:
    """Cada medida que passa do limite, com o método que a tem; ``None`` se nenhuma passa."""
    if found is None or found.generated:
        return None
    parts = [
        _part(found.longest, METHOD_MAX_LINES, "linhas"),
        _part(found.branchiest, METHOD_MAX_BRANCHES, "pontos de decisão"),
        _part(found.deepest, METHOD_MAX_DEPTH, "níveis de aninhamento"),
    ]
    shown = [part for part in parts if part]
    return "; ".join(shown) if shown else None


def _part(standout: Standout | None, limit: int, unit: str) -> str | None:
    if standout is None or standout.value < limit:
        return None
    return f"{standout.name} (linha {standout.line}) tem {standout.value} {unit} (limite {limit})"
