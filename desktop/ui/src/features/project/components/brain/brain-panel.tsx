import { LinkButton, StatusChip } from '@/shared/components';
import { useCopyToClipboard } from '@/shared/hooks';
import { formatEngineDate } from '@/shared/utils';
import { pathTo } from '@/shared/routing';
import { Button } from '@mariliz/ui-kit';
import { useNavigate } from 'react-router';

import { askText } from '../../domain/brain/brain-ask';
import { ancestorsOf, linksOf, type BrainIndex, type BrainLink } from '../../domain/brain/brain-graph';
import { impactOf } from '../../domain/brain/brain-impact';
import type { BrainNode, BrainRelation } from '../../domain/brain/brain-model';
import { INDEXING_LABEL } from '../../domain/brain/brain-table';
import {
  ambiguityText,
  brokenLabel,
  CATEGORY_LABEL,
  confidenceLabel,
  filesText,
  proofLabel,
  RELATION_INVERSE_LABEL,
  RELATION_LABEL
} from '../../domain/brain/brain-text';
import type { KnowledgeAreaId } from '../../domain/knowledge-areas';
import { count } from '../../domain/knowledge-text';
import { BrainAskMenu } from './brain-ask-menu';
import { BrainHarnessDetails } from './brain-harness-details';
import styles from './brain.module.scss';

interface PanelProps {
  index: BrainIndex;
  node: BrainNode;
  onSelect: (id: string) => void;
  onOpenArea: (area: KnowledgeAreaId) => void;
  /** Abrir e recolher um módulo: no mapa desenhado é por aqui, e na lista também. */
  modules: { open: (moduleId: string) => void; close: (moduleId: string) => void; opening: ReadonlySet<string> };
  /** Leva a câmera até o nó; ausente quando a máquina não desenha o mapa. */
  onViewInMap?: () => void;
  /** Mostra só o nó e os vizinhos diretos (o filtro de profundidade em 1), e volta a mostrar tudo. */
  neighborhood: { isolated: boolean; toggle: () => void };
}

/** Onde a tela do próprio registro mora, para quem quer editar ou aprovar em vez de só ler. */
const AREA_OF: Partial<Record<BrainNode['category'], { area: KnowledgeAreaId; label: string }>> = {
  knowledge: { area: 'approved', label: 'Abrir em Conhecimento aprovado' },
  shared: { area: 'library', label: 'Abrir na Biblioteca compartilhada' },
  decision: { area: 'decisions', label: 'Abrir em Decisões registradas' },
  external: { area: 'external', label: 'Abrir em Fontes externas' }
};

const NO_ANCHOR_NOTE = 'Decisões não têm âncora em arquivo no índice: ela fica ligada ao projeto, não a um código.';

/** Agrupa por tipo de relação, na ordem em que a lista a conta. */
function byKind(links: BrainLink[]): [BrainRelation, BrainLink[]][] {
  const groups = new Map<BrainRelation, BrainLink[]>();
  for (const link of links) groups.set(link.edge.kind, [...(groups.get(link.edge.kind) ?? []), link]);
  return [...groups.entries()];
}

/**
 * O que o Spock sabe do nó escolhido, e só isso: cada seção some quando não há o que dizer. Relações e impacto vêm do mapa do
 * índice e dizem que só mostram o que o mapa enxerga.
 */
export function BrainPanel({ index, node, onSelect, onOpenArea, modules, onViewInMap, neighborhood }: PanelProps) {
  const links = linksOf(index, node.id);
  const impact = impactOf(index, node.id);
  const anchoredBy = links.in.filter((link) => link.edge.kind === 'anchors');
  const relations = {
    out: byKind(links.out),
    in: byKind(links.in.filter((link) => link.edge.kind !== 'anchors'))
  };
  const hasRelations = relations.out.length > 0 || relations.in.length > 0;
  const trail = ancestorsOf(index, node.id).filter((ancestor) => ancestor.category !== 'project');
  const { evidence } = node;
  const area = AREA_OF[node.category];
  const clipboard = useCopyToClipboard({ resetAfterMs: 2000 });
  const navigate = useNavigate();
  const ask = askText(index, node);
  const copyable = node.category === 'file' ? node.detail : node.category === 'module' ? node.label : null;

  const linkButton = (target: BrainNode) => <LinkButton onClick={() => onSelect(target.id)}>{target.label}</LinkButton>;

  return (
    <section className={styles.panel} aria-label={`Detalhe de ${node.label}`}>
      <h3 className={styles.panelTitle}>{node.label}</h3>
      <p className={styles.panelCategory}>
        <StatusChip tone="neutral">{CATEGORY_LABEL[node.category]}</StatusChip>
        {node.outdated ? <StatusChip tone="warning">Desatualizado</StatusChip> : null}
        {node.gaps.length > 0 ? <StatusChip tone="warning">Com lacuna</StatusChip> : null}
        {node.file ? <StatusChip tone="neutral">{INDEXING_LABEL[node.file.state]}</StatusChip> : null}
        {trail.length > 0 ? (
          <span className={styles.panelTrail}>em {trail.map((ancestor) => ancestor.label).join(' › ')}</span>
        ) : null}
      </p>

      <div className={styles.actions}>
        {onViewInMap ? (
          <Button type="button" variant="outlined" size="small" onClick={onViewInMap}>
            Ver no mapa
          </Button>
        ) : null}
        {hasRelations || node.category === 'file' || node.category === 'module' ? (
          <Button
            type="button"
            variant="outlined"
            size="small"
            aria-pressed={neighborhood.isolated}
            onClick={neighborhood.toggle}
          >
            {neighborhood.isolated ? 'Mostrar o mapa todo' : 'Isolar a vizinhança'}
          </Button>
        ) : null}
        {copyable ? (
          <Button type="button" variant="outlined" size="small" onClick={() => void clipboard.copy(copyable)}>
            {clipboard.state === 'copied' ? 'Copiado' : 'Copiar caminho'}
          </Button>
        ) : null}
        {node.category === 'module' && node.module && node.module.members > 0 ? (
          node.module.loaded ? (
            <Button
              type="button"
              variant="outlined"
              size="small"
              onClick={() => modules.close(node.id.slice('module:'.length))}
            >
              Recolher o módulo
            </Button>
          ) : (
            <Button
              type="button"
              variant="outlined"
              size="small"
              disabled={modules.opening.has(node.id.slice('module:'.length))}
              onClick={() => modules.open(node.id.slice('module:'.length))}
            >
              Abrir os arquivos do módulo
            </Button>
          )
        ) : null}
        {area ? (
          <Button type="button" variant="outlined" size="small" onClick={() => onOpenArea(area.area)}>
            {area.label}
          </Button>
        ) : null}
        {node.category === 'harness' ? (
          <Button type="button" variant="outlined" size="small" onClick={() => void navigate(pathTo('projectHarness'))}>
            Abrir no Harness
          </Button>
        ) : null}
      </div>
      {ask ? <BrainAskMenu key={node.id} text={ask} /> : null}

      {node.outdated ? (
        <p className={styles.warning} role="status">
          {node.category === 'knowledge'
            ? 'A âncora já não confere com o arquivo.'
            : node.category === 'external'
              ? 'Tem itens desatualizados ou pendentes no índice.'
              : node.category === 'harness'
                ? 'Um arquivo deste componente foi alterado à mão ou está ausente.'
                : node.category === 'module'
                  ? 'Tem arquivos desatualizados ou pendentes no índice.'
                  : 'Mudou depois de entrar no índice.'}
        </p>
      ) : null}

      {node.category === 'file' && node.file ? (
        <div className={styles.section}>
          <h4 className={styles.sectionTitle}>Arquivo</h4>
          <p className={`${styles.text} ${styles.mono}`}>{node.detail}</p>
          <p className={`${styles.text} ${styles.muted}`}>
            {node.file.language}
            {node.file.test ? ' · teste' : ''}
          </p>
        </div>
      ) : null}

      {node.category === 'module' && node.module ? (
        <div className={styles.section}>
          <h4 className={styles.sectionTitle}>Módulo</h4>
          <p className={styles.text}>
            {filesText(node.module.members)} no índice ·{' '}
            {count(node.module.internal, 'relação interna', 'relações internas')}
          </p>
          {!node.module.loaded ? (
            <p className={`${styles.text} ${styles.muted}`}>Abra o módulo para ver os arquivos dele.</p>
          ) : null}
        </div>
      ) : null}

      {node.text ? (
        <div className={styles.section}>
          <h4 className={styles.sectionTitle}>Descrição</h4>
          <p className={styles.text}>{node.text}</p>
        </div>
      ) : null}

      {node.category !== 'file' && node.category !== 'module' && node.detail ? (
        <div className={styles.section}>
          <h4 className={styles.sectionTitle}>Tipo</h4>
          <p className={styles.text}>{node.detail}</p>
        </div>
      ) : null}

      {node.origin ? (
        <div className={styles.section}>
          <h4 className={styles.sectionTitle}>Origem</h4>
          <p className={styles.text}>{node.origin}</p>
        </div>
      ) : null}

      {node.harness ? <BrainHarnessDetails harness={node.harness} /> : null}

      {node.category === 'file' ||
      node.category === 'module' ||
      node.category === 'knowledge' ||
      node.category === 'harness' ? (
        <div className={styles.section}>
          <h4 className={styles.sectionTitle}>Relações</h4>
          {hasRelations ? (
            <>
              {[
                ...relations.out.map((group) => ['out', group] as const),
                ...relations.in.map((group) => ['in', group] as const)
              ].map(([side, [kind, group]]) => (
                <div key={`${side}:${kind}`}>
                  <p className={`${styles.text} ${styles.muted}`}>
                    {side === 'out' ? `Este ${RELATION_LABEL[kind]}` : `É ${RELATION_INVERSE_LABEL[kind]}`}
                  </p>
                  <ul className={styles.list}>
                    {group.map(({ edge, node: other }) => (
                      <li key={edge.id}>
                        {linkButton(other)}
                        {edge.count > 1 ? ` (${edge.count})` : ''}
                        {edge.proof === 'broken' ? (
                          <StatusChip tone="warning">{brokenLabel(edge.kind)}</StatusChip>
                        ) : null}
                        {edge.confidence === 'ambiguous' ? (
                          <StatusChip tone="warning">Relação {confidenceLabel(edge.confidence)}</StatusChip>
                        ) : edge.confidence ? (
                          <span className={styles.muted}> · {confidenceLabel(edge.confidence)}</span>
                        ) : null}
                        {ambiguityText(edge) ? <span className={styles.muted}> {ambiguityText(edge)}</span> : null}
                        <span className="visually-hidden"> {proofLabel(edge.kind, edge.proof)}</span>
                      </li>
                    ))}
                  </ul>
                </div>
              ))}
            </>
          ) : (
            <p className={`${styles.text} ${styles.muted}`}>
              Nenhuma relação mapeada
              {node.file?.unmapped ? `: o mapa não tem extrator para ${node.file.language}.` : '.'}
            </p>
          )}
        </div>
      ) : null}

      {node.category === 'decision' ? <p className={`${styles.text} ${styles.muted}`}>{NO_ANCHOR_NOTE}</p> : null}

      {anchoredBy.length > 0 ? (
        <div className={styles.section}>
          <h4 className={styles.sectionTitle}>Conhecimento ancorado aqui</h4>
          <ul className={styles.list}>
            {anchoredBy.map(({ edge, node: other }) => (
              <li key={edge.id}>
                {linkButton(other)}
                {edge.proof === 'broken' ? ' · âncora quebrada' : ''}
              </li>
            ))}
          </ul>
        </div>
      ) : null}

      {evidence ? (
        <div className={styles.section}>
          <h4 className={styles.sectionTitle}>Evidências</h4>
          <ul className={styles.list}>
            {evidence.commits > 0 ? <li>{count(evidence.commits, 'commit tocou', 'commits tocaram')} aqui</li> : null}
            {evidence.pullRequests > 0 ? (
              <li>{count(evidence.pullRequests, 'pull request liga', 'pull requests ligam')} a este item</li>
            ) : null}
            {evidence.anchored > 0 ? (
              <li>{count(evidence.anchored, 'execução ou revisão ancorou', 'execuções ou revisões ancoraram')} aqui</li>
            ) : null}
            {evidence.violations > 0 ? (
              <li className={styles.warning}>
                {count(evidence.violations, 'violação de arquitetura', 'violações de arquitetura')}
              </li>
            ) : null}
          </ul>
        </div>
      ) : null}

      {node.gaps.length > 0 ? (
        <div className={styles.section}>
          <h4 className={styles.sectionTitle}>O que o Spock não sabe</h4>
          <ul className={`${styles.list} ${styles.warning}`}>
            {node.gaps.map((gap) => (
              <li key={gap}>{gap}</li>
            ))}
          </ul>
        </div>
      ) : null}

      {node.indexedAt ? (
        <div className={styles.section}>
          <h4 className={styles.sectionTitle}>Última atualização</h4>
          <p className={styles.text}>{formatEngineDate(node.indexedAt)}</p>
        </div>
      ) : null}

      {impact.direct.length > 0 ? (
        <div className={styles.section}>
          <h4 className={styles.sectionTitle}>Impacto</h4>
          <p className={`${styles.text} ${styles.muted}`}>
            Só o que o mapa enxerga: {count(impact.direct.length, 'dependente direto', 'dependentes diretos')}
            {impact.second.length > 0 ? ` e ${count(impact.second.length, 'de segundo grau', 'de segundo grau')}` : ''}.
          </p>
          <ul className={styles.list}>
            {[...impact.direct, ...impact.second].map((other) => (
              <li key={other.id}>
                {linkButton(other)}
                {impact.second.includes(other) ? ' · segundo grau' : ''}
              </li>
            ))}
          </ul>
        </div>
      ) : null}
    </section>
  );
}
