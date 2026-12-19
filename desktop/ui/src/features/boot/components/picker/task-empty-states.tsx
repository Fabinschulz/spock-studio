import { EmptyState } from '@/shared/components';
import { Button } from '@mariliz/ui-kit';

export function NoOpenTasks({ removed }: { removed: boolean }) {
  return removed ? (
    <EmptyState title="Você removeu todas as tarefas desta lista">
      Elas continuam no Jira ou no GitHub. Use o botão abaixo para trazê-las de volta.
    </EmptyState>
  ) : (
    <EmptyState title="Nenhuma tarefa aberta">
      O Spock não encontrou tarefas abertas nas fontes conectadas a este projeto. Quando elas aparecerem no Jira ou no
      GitHub, entram aqui na próxima sincronização.
    </EmptyState>
  );
}

/** A lista ainda vazia enquanto a fonte é lida: dizer "nenhuma tarefa" agora seria afirmar o que ninguém conferiu. */
export function ReadingTasks({ source }: { source: string }) {
  return (
    <EmptyState title="Lendo as tarefas">
      O Spock está buscando as tarefas abertas {source ? `no ${source}` : 'nas fontes do projeto'} agora. Elas aparecem
      aqui assim que a leitura terminar.
    </EmptyState>
  );
}

export function NoMatchingTasks({ total, onClear }: { total: number; onClear: () => void }) {
  return (
    <EmptyState
      title="Nenhuma tarefa com esses filtros"
      action={
        <Button type="button" variant="outlined" color="inherit" size="small" onClick={onClear}>
          Limpar filtros
        </Button>
      }
    >
      As {total} tarefas abertas continuam na lista; os filtros e a busca é que escondem todas.
    </EmptyState>
  );
}
