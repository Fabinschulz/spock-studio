import '@testing-library/jest-dom/vitest';

// O jsdom não mede texto. O CodeMirror pergunta ao Range onde cada trecho está (clique, cursor); sem layout a resposta honesta
// é "em lugar nenhum", e isso basta para os testes de comportamento.
if (!Range.prototype.getClientRects) {
  Range.prototype.getClientRects = () => {
    const none: DOMRect[] = [];
    return Object.assign(none, { item: () => null }) as unknown as DOMRectList;
  };
}
if (!Range.prototype.getBoundingClientRect) {
  Range.prototype.getBoundingClientRect = () => new DOMRect();
}

// O jsdom não desenha. A biblioteca de gráficos mede o texto dos eixos num canvas e, sem ele, usa a estimativa dela: basta
// dizer que não há contexto, em vez de deixar o jsdom avisar que o canvas não foi implementado a cada gráfico.
HTMLCanvasElement.prototype.getContext = () => null;
