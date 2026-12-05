import { EmptyState } from '@/shared/components';
import { Button } from '@mariliz/ui-kit';

/** O projeto ainda não tem banco: o caminho é cadastrar um, e o botão leva direto ao formulário. */
export function NoDatabase({ onConfigure }: { onConfigure: () => void }) {
  return (
    <EmptyState title="Nenhum banco ligado a este projeto">
      Cadastre um banco para explorar as tabelas, rodar consultas de leitura e ver o diagrama de relações.
      <div>
        <Button type="button" variant="contained" onClick={onConfigure}>
          Cadastrar um banco
        </Button>
      </div>
    </EmptyState>
  );
}
