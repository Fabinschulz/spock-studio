"""A camada de qualidade: tamanho e complexidade aproximada do arquivo (``knowledge.code_metrics``), na mesma passada das relações.

Não produz aresta nem chave: só ``Relations.metrics``, que o índice grava à parte (``knowledge.metrics_rows``). Ficar numa camada própria, e não dentro da léxica,
faz a reextração por linguagem tocar só C#, TypeScript, JavaScript e Python (JSON, Java e Kotlin continuam com o resumo de antes) e deixa a versão da camada
léxica dizer só o que ela devolve.
"""

from __future__ import annotations

from knowledge import code_metrics
from knowledge.chunking import language_of
from knowledge.structure import Relations


class QualityExtractor:
    name = "quality"
    # Sobe quando o que ``code_metrics.measure`` devolve muda (uma regra de contagem nova, um teto novo).
    # 1: linhas, linhas de código, métodos e os três métodos que mais se destacam, em C#, TypeScript, JavaScript e Python.
    version = 1
    languages = code_metrics.LANGUAGES

    def extract(self, path: str, text: str) -> Relations:
        return Relations(metrics=code_metrics.measure(path, language_of(path), text))
