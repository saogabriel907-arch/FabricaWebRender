BEGIN;

CREATE TABLE IF NOT EXISTS public.amostras_microbia (
    id_ordem bigint PRIMARY KEY,
    lote text NOT NULL DEFAULT '',
    produto text NOT NULL DEFAULT '',
    laboratorio text NOT NULL DEFAULT 'Microbia L',
    status text NOT NULL DEFAULT 'Pendente'
        CHECK (status IN ('Pendente', 'Separada', 'Enviada', 'Laudo recebido', 'Encerrada')),
    data_envio date,
    data_prevista_laudo date,
    protocolo_laboratorio text NOT NULL DEFAULT '',
    resultado text NOT NULL DEFAULT '',
    observacoes text NOT NULL DEFAULT '',
    laudo_path text NOT NULL DEFAULT '',
    created_at timestamp with time zone NOT NULL DEFAULT now(),
    updated_at timestamp with time zone NOT NULL DEFAULT now()
);

ALTER TABLE public.amostras_microbia
    ADD COLUMN IF NOT EXISTS produto text NOT NULL DEFAULT '',
    ADD COLUMN IF NOT EXISTS data_prevista_laudo date,
    ADD COLUMN IF NOT EXISTS laudo_path text NOT NULL DEFAULT '';

ALTER TABLE public.amostras_microbia
    DROP CONSTRAINT IF EXISTS amostras_microbia_status_check;

ALTER TABLE public.amostras_microbia
    ADD CONSTRAINT amostras_microbia_status_check
        CHECK (status IN (
            'Pendente',
            'Separada',
            'Enviada',
            'Laudo recebido',
            'Encerrada',
            'Dispensada'
        ));

CREATE INDEX IF NOT EXISTS idx_amostras_microbia_status_updated
    ON public.amostras_microbia (status, updated_at DESC);

ALTER TABLE public.amostras_microbia ENABLE ROW LEVEL SECURITY;

REVOKE ALL PRIVILEGES ON TABLE public.amostras_microbia
FROM anon, authenticated;

GRANT SELECT, INSERT, UPDATE, DELETE
ON TABLE public.amostras_microbia
TO service_role;

INSERT INTO storage.buckets (id, name, public, file_size_limit, allowed_mime_types)
VALUES (
    'laudos-microbia',
    'laudos-microbia',
    false,
    10485760,
    ARRAY['application/pdf']
)
ON CONFLICT (id) DO UPDATE
SET public = false,
    file_size_limit = 10485760,
    allowed_mime_types = ARRAY['application/pdf'];

COMMIT;
