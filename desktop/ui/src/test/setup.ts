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
