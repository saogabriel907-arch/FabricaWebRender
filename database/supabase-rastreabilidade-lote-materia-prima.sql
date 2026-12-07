BEGIN;

ALTER TABLE public.rastreabilidade_movimentacoes
    ADD COLUMN IF NOT EXISTS lote_materia_prima text;

NOTIFY pgrst, 'reload schema';

COMMIT;
