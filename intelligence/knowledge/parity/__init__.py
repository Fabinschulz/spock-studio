"""O espaço de comparação de um par de projetos (legado e moderno): um terceiro lugar, que não vive em nenhum dos dois índices.

Cada módulo tem uma responsabilidade. ``sides`` lê os dois índices somente para leitura, pela fatia de ``knowledge.analysis.slice``; ``store`` é o
armazenamento próprio do par, com a revisão do grafo de cada lado gravada; ``report`` monta o que a resposta diz (função pura); ``space`` junta os
três nas operações ``status``, ``open`` e ``drop``. Nada aqui grava em índice de projeto, e apagar o espaço não muda o conhecimento de nenhum dos
dois. Documento 5, seção 5.1, de ``docs/project-brain/intelligence-2``.
"""
