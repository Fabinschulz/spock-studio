// Oraculo de imports de TypeScript: o proprio compilador do projeto resolve cada especificador. Somente leitura.
const path = require("path");
const fs = require("fs");
const [root, out] = process.argv.slice(2);
const ts = require(path.join(root, "node_modules", "typescript"));

const configPath = ts.findConfigFile(root, ts.sys.fileExists, "tsconfig.json");
const config = ts.readConfigFile(configPath, ts.sys.readFile);
const parsed = ts.parseJsonConfigFileContent(config.config, ts.sys, root);
const options = { ...parsed.options, noEmit: true, incremental: false, composite: false, tsBuildInfoFile: undefined };
const host = ts.createCompilerHost(options);
const program = ts.createProgram(parsed.fileNames, options, host);
const rel = (p) => path.relative(root, p).split(path.sep).join("/");
const inProject = (p) => !p.includes("node_modules") && !rel(p).startsWith("..") && !p.endsWith(".d.ts");

const files = [];
const edges = {};
for (const sf of program.getSourceFiles()) {
  if (!inProject(sf.fileName)) continue;
  const from = rel(sf.fileName);
  files.push(from);
  const specs = [];
  const visit = (node) => {
    if ((ts.isImportDeclaration(node) || ts.isExportDeclaration(node)) && node.moduleSpecifier && ts.isStringLiteral(node.moduleSpecifier)) specs.push(node.moduleSpecifier.text);
    if (ts.isImportEqualsDeclaration(node) && ts.isExternalModuleReference(node.moduleReference) && ts.isStringLiteral(node.moduleReference.expression)) specs.push(node.moduleReference.expression.text);
    if (ts.isCallExpression(node) && node.arguments.length === 1 && ts.isStringLiteral(node.arguments[0])) {
      if (node.expression.kind === ts.SyntaxKind.ImportKeyword || (ts.isIdentifier(node.expression) && node.expression.text === "require")) specs.push(node.arguments[0].text);
    }
    ts.forEachChild(node, visit);
  };
  visit(sf);
  for (const spec of specs) {
    const resolved = ts.resolveModuleName(spec, sf.fileName, options, host).resolvedModule;
    if (!resolved) continue;
    const to = resolved.resolvedFileName;
    if (!inProject(to) && !to.endsWith(".d.ts")) continue;
    if (to.includes("node_modules")) continue;
    const target = rel(to);
    if (target === from) continue;
    (edges[from] ||= {})[target] = 1;
  }
}
fs.writeFileSync(out, JSON.stringify({ files, edges }));
console.error(`arquivos: ${files.length}, com saida: ${Object.keys(edges).length}, arestas: ${Object.values(edges).reduce((a, e) => a + Object.keys(e).length, 0)}`);
