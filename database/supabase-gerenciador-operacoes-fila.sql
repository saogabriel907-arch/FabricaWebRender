BEGIN;

CREATE TABLE IF NOT EXISTS public.gerenciador_operacoes_solicitadas (
    id uuid PRIMARY KEY,
    solicitante_id uuid NOT NULL,
    solicitante_email text NOT NULL,
    operacao text NOT NULL CHECK (operacao IN (
        'registrar_entrada',
        'registrar_entrada_materia_prima',
        'salvar_insumo',
        'salvar_operario',
        'estornar_baixa',
        'criar_ordem',
        'alterar_status_ordem',
        'salvar_item_ordem',
        'salvar_ordem',
        'salvar_historico_materia_prima',
        'salvar_reagente_lab'
    )),
    payload jsonb NOT NULL CHECK (jsonb_typeof(payload) = 'object'),
    status text NOT NULL DEFAULT 'Pendente'
        CHECK (status IN ('Pendente', 'Concluida', 'Rejeitada')),
    resultado jsonb,
    erro text,
    criada_em timestamp with time zone NOT NULL DEFAULT now(),
    concluida_em timestamp with time zone
);

CREATE INDEX IF NOT EXISTS ix_gerenciador_operacoes_status_criada
    ON public.gerenciador_operacoes_solicitadas (status, criada_em);

CREATE INDEX IF NOT EXISTS ix_gerenciador_operacoes_solicitante_criada
    ON public.gerenciador_operacoes_solicitadas (solicitante_id, criada_em DESC);

CREATE TABLE IF NOT EXISTS public.gerenciador_reagentes (
    id_insumo_lab bigint PRIMARY KEY,
    nome text NOT NULL,
    categoria text,
    lote text,
    data_fabricacao timestamp without time zone,
    data_validade timestamp without time zone,
    data_abertura timestamp without time zone,
    quantidade_estoque numeric NOT NULL DEFAULT 0,
    unidade_medida text,
    estoque_minimo numeric NOT NULL DEFAULT 0,
    ativo boolean NOT NULL DEFAULT true
);

ALTER TABLE public.gerenciador_reagentes ENABLE ROW LEVEL SECURITY;
REVOKE ALL PRIVILEGES ON TABLE public.gerenciador_reagentes FROM PUBLIC, anon, authenticated;
GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE public.gerenciador_reagentes TO service_role;

ALTER TABLE public.gerenciador_operacoes_solicitadas ENABLE ROW LEVEL SECURITY;
REVOKE ALL PRIVILEGES ON TABLE public.gerenciador_operacoes_solicitadas
    FROM PUBLIC, anon, authenticated;
GRANT SELECT, INSERT, UPDATE ON TABLE public.gerenciador_operacoes_solicitadas
    TO service_role;

CREATE OR REPLACE FUNCTION public.gerenciador_enfileirar_operacao(
    p_solicitacao_id uuid,
    p_operacao text,
    p_payload jsonb,
    p_usuario_id uuid,
    p_usuario_email text
)
RETURNS uuid
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = public, pg_temp
AS $$
DECLARE
    v_existente public.gerenciador_operacoes_solicitadas%ROWTYPE;
BEGIN
    IF p_solicitacao_id IS NULL
       OR p_usuario_id IS NULL
       OR nullif(btrim(p_usuario_email), '') IS NULL THEN
        RAISE EXCEPTION 'A identificação da solicitação e do usuário é obrigatória.';
    END IF;

    IF p_operacao NOT IN (
        'registrar_entrada',
        'registrar_entrada_materia_prima',
        'salvar_insumo',
        'salvar_operario',
        'estornar_baixa',
        'criar_ordem',
        'alterar_status_ordem',
        'salvar_item_ordem',
        'salvar_ordem',
        'salvar_historico_materia_prima',
        'salvar_reagente_lab'
    ) THEN
        RAISE EXCEPTION 'A operação solicitada não é permitida.';
    END IF;

    IF p_payload IS NULL
       OR jsonb_typeof(p_payload) <> 'object'
       OR octet_length(p_payload::text) > 65536 THEN
        RAISE EXCEPTION 'Os dados da operação são inválidos ou excedem o limite permitido.';
    END IF;

    INSERT INTO public.gerenciador_operacoes_solicitadas (
        id, solicitante_id, solicitante_email, operacao, payload
    )
    VALUES (
        p_solicitacao_id, p_usuario_id, btrim(p_usuario_email), p_operacao, p_payload
    )
    ON CONFLICT (id) DO NOTHING;

    IF NOT FOUND THEN
        SELECT *
        INTO v_existente
        FROM public.gerenciador_operacoes_solicitadas
        WHERE id = p_solicitacao_id;

        IF NOT FOUND
           OR v_existente.solicitante_id <> p_usuario_id
           OR v_existente.operacao <> p_operacao
           OR v_existente.payload <> p_payload THEN
            RAISE EXCEPTION 'O identificador da solicitação já foi usado com outros dados.';
        END IF;
    END IF;

    RETURN p_solicitacao_id;
END;
$$;

REVOKE ALL ON FUNCTION public.gerenciador_enfileirar_operacao(uuid, text, jsonb, uuid, text)
    FROM PUBLIC, anon, authenticated;
GRANT EXECUTE ON FUNCTION public.gerenciador_enfileirar_operacao(uuid, text, jsonb, uuid, text)
    TO service_role;

NOTIFY pgrst, 'reload schema';
COMMIT;
