import 'dart:convert';
import 'dart:io';
import 'package:analyzer/dart/analysis/features.dart';
import 'package:analyzer/dart/analysis/utilities.dart';
import 'package:analyzer/dart/ast/ast.dart';

// Entrada: raiz da copia exportada, nome do pacote, saida.
void main(List<String> args) {
  final root = Directory(args[0]).absolute.path.replaceAll('\\', '/');
  final package = args[1];
  final files = <String>[];
  final edges = <String, Map<String, int>>{};
  for (final entity in Directory(root).listSync(recursive: true)) {
    if (entity is! File || !entity.path.endsWith('.dart')) continue;
    final path = entity.path.replaceAll('\\', '/');
    final rel = path.substring(root.length + 1);
    files.add(rel);
    final result = parseString(content: entity.readAsStringSync(), throwIfDiagnostics: false);
    for (final directive in result.unit.directives) {
      String? uri;
      if (directive is UriBasedDirective) uri = directive.uri.stringValue;
      if (uri == null || uri.startsWith('dart:')) continue;
      String? target;
      if (uri.startsWith('package:$package/')) {
        target = 'lib/${uri.substring('package:$package/'.length)}';
      } else if (!uri.contains(':')) {
        final base = rel.contains('/') ? rel.substring(0, rel.lastIndexOf('/')) : '';
        target = Uri.parse('$base/$uri').normalizePath().toString();
        if (target.startsWith('/')) target = target.substring(1);
      }
      if (target == null || target == rel) continue;
      (edges[rel] ??= {})[target] = 1;
    }
  }
  File(args[2]).writeAsStringSync(jsonEncode({'files': files, 'edges': edges}));
  stderr.writeln('arquivos: ${files.length}, com saida: ${edges.length}, arestas: ${edges.values.fold<int>(0, (a, e) => a + e.length)}');
}
