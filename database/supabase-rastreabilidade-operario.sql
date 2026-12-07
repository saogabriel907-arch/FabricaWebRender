BEGIN;

ALTER TABLE public.rastreabilidade_movimentacoes
    ADD COLUMN IF NOT EXISTS operario text;

NOTIFY pgrst, 'reload schema';

COMMIT;
