import type { DatabaseView } from '@/shared/schema';
import { useCallback, useMemo, useState } from 'react';

import type { DatabaseInput } from '../service/database-api';
import {
  EMPTY_FORM,
  formFrom,
  toInput,
  validateForm,
  type ConnectionForm,
  type FieldName,
  type FormErrors
} from '../domain/connection-form';

/**
 * O rascunho do formulário de conexão. Um erro só aparece depois que a pessoa saiu do campo ou tentou salvar: ninguém é
 * repreendido por não ter terminado de digitar. Os dados ficam enquanto o painel está aberto, e saem de vez ao fechar.
 */
export function useConnectionForm() {
  const [form, setForm] = useState<ConnectionForm>(EMPTY_FORM);
  const [editing, setEditing] = useState(false);
  const [touched, setTouched] = useState<ReadonlySet<FieldName>>(new Set());
  const [attempted, setAttempted] = useState(false);

  const errors = useMemo(() => validateForm(form, editing), [form, editing]);
  const visibleErrors = useMemo<FormErrors>(
    () =>
      attempted
        ? errors
        : Object.fromEntries(Object.entries(errors).filter(([field]) => touched.has(field as FieldName))),
    [attempted, errors, touched]
  );

  /** Abre limpo para um banco novo, ou com o que foi salvo (sem a senha) para editar. */
  const begin = useCallback((database: DatabaseView | null) => {
    setForm(database ? formFrom(database) : EMPTY_FORM);
    setEditing(database !== null);
    setTouched(new Set());
    setAttempted(false);
  }, []);

  /** A senha sai da memória da tela assim que o motor a recebe. */
  const clear = useCallback(() => begin(null), [begin]);

  const update = useCallback((patch: Partial<ConnectionForm>) => setForm((current) => ({ ...current, ...patch })), []);

  const touch = useCallback(
    (field: FieldName) => setTouched((current) => (current.has(field) ? current : new Set(current).add(field))),
    []
  );

  /** Marca a tentativa e entrega o pedido pronto, ou `null` se algo ainda está errado. */
  const submit = useCallback((): DatabaseInput | null => {
    setAttempted(true);
    return Object.keys(errors).length === 0 ? toInput(form) : null;
  }, [errors, form]);

  return { form, editing, errors: visibleErrors, update, touch, begin, clear, submit };
}
