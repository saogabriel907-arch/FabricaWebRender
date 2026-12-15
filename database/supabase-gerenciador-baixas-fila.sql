BEGIN;

CREATE TABLE IF NOT EXISTS public.gerenciador_baixas_solicitadas (
    id uuid PRIMARY KEY,
    solicitante_id uuid NOT NULL,
    solicitante_email text NOT NULL,
    ordem_id bigint NOT NULL,
    tipo text NOT NULL CHECK (tipo IN ('Fardo', 'Bobina')),
    insumo_id bigint NOT NULL,
    produto_id bigint,
    operario_nome text NOT NULL,
    quantidade numeric(18, 2) NOT NULL CHECK (quantidade > 0),
    lote_bobina text,
    status text NOT NULL DEFAULT 'Pendente'
        CHECK (status IN ('Pendente', 'Concluida', 'Rejeitada')),
    id_movimentacao bigint,
    erro text,
    criada_em timestamp with time zone NOT NULL DEFAULT now(),
    concluida_em timestamp with time zone
);

CREATE INDEX IF NOT EXISTS ix_gerenciador_baixas_solicitadas_status_criada
    ON public.gerenciador_baixas_solicitadas (status, criada_em);

CREATE INDEX IF NOT EXISTS ix_gerenciador_baixas_solicitadas_solicitante_criada
    ON public.gerenciador_baixas_solicitadas (solicitante_id, criada_em DESC);

ALTER TABLE public.gerenciador_baixas_solicitadas ENABLE ROW LEVEL SECURITY;
REVOKE ALL PRIVILEGES ON TABLE public.gerenciador_baixas_solicitadas
    FROM PUBLIC, anon, authenticated;
GRANT SELECT, INSERT, UPDATE ON TABLE public.gerenciador_baixas_solicitadas
    TO service_role;

CREATE OR REPLACE FUNCTION public.gerenciador_solicitar_baixa(
    p_solicitacao_id uuid,
    p_ordem_id bigint,
    p_tipo text,
    p_insumo_id bigint,
    p_produto_id bigint,
    p_operario_id bigint,
    p_quantidade numeric,
    p_lote_bobina text,
    p_usuario_id uuid,
    p_usuario_email text
)
RETURNS uuid
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = public, pg_temp
AS $$
DECLARE
    v_ordem public.rastreabilidade_ordens%ROWTYPE;
    v_insumo public.tabela_estoque%ROWTYPE;
    v_operario public.gerenciador_operarios%ROWTYPE;
    v_existente public.gerenciador_baixas_solicitadas%ROWTYPE;
    v_lote_bobina text;
BEGIN
    IF p_solicitacao_id IS NULL
       OR p_usuario_id IS NULL
       OR nullif(btrim(p_usuario_email), '') IS NULL THEN
        RAISE EXCEPTION 'A identificação da solicitação e do usuário é obrigatória.';
    END IF;

    IF p_ordem_id IS NULL OR p_ordem_id <= 0
       OR p_insumo_id IS NULL OR p_insumo_id <= 0
       OR p_operario_id IS NULL OR p_operario_id <= 0
       OR p_quantidade IS NULL OR p_quantidade <= 0
       OR p_tipo NOT IN ('Fardo', 'Bobina') THEN
        RAISE EXCEPTION 'Os dados da baixa são inválidos.';
    END IF;

    IF p_quantidade <> round(p_quantidade, 2) THEN
        RAISE EXCEPTION 'A quantidade deve ter no máximo duas casas decimais.';
    END IF;

    IF length(coalesce(p_lote_bobina, '')) > 100 THEN
        RAISE EXCEPTION 'O lote da bobina deve ter no máximo 100 caracteres.';
    END IF;

    IF p_tipo = 'Bobina' AND p_produto_id IS NOT NULL THEN
        RAISE EXCEPTION 'A baixa de bobina não deve ter produto acabado associado.';
    END IF;

    SELECT *
    INTO v_ordem
    FROM public.rastreabilidade_ordens
    WHERE id_ordem = p_ordem_id
      AND status = 'Em Aberto';

    IF NOT FOUND THEN
        RAISE EXCEPTION 'A OP selecionada não está aberta.';
    END IF;

    SELECT *
    INTO v_insumo
    FROM public.tabela_estoque
    WHERE id_insumo = p_insumo_id
      AND ativo
      AND lower(coalesce(categoria, '')) = lower(p_tipo);

    IF NOT FOUND THEN
        RAISE EXCEPTION 'O insumo selecionado não está ativo ou não corresponde ao tipo da baixa.';
    END IF;

    SELECT *
    INTO v_operario
    FROM public.gerenciador_operarios
    WHERE id_operario = p_operario_id
      AND ativo
      AND (
          (p_tipo = 'Fardo' AND setor = 'Fardo')
          OR (
              p_tipo = 'Bobina'
              AND (setor = 'Bobina' OR lower(cargo) LIKE '%bobina%')
          )
      );

    IF NOT FOUND THEN
        RAISE EXCEPTION 'O operador selecionado não está ativo ou não pertence ao setor da baixa.';
    END IF;

    IF p_tipo = 'Fardo'
       AND jsonb_array_length(coalesce(v_ordem.produtos, '[]'::jsonb)) > 0
       AND (
           p_produto_id IS NULL
           OR NOT EXISTS (
               SELECT 1
               FROM jsonb_array_elements(coalesce(v_ordem.produtos, '[]'::jsonb)) AS produto
               WHERE (produto->>'id_insumo')::bigint = p_produto_id
           )
       ) THEN
        RAISE EXCEPTION 'Selecione um produto acabado que pertença a esta OP.';
    END IF;

    v_lote_bobina := CASE
        WHEN p_tipo = 'Bobina' THEN nullif(btrim(p_lote_bobina), '')
        ELSE NULL
    END;

    INSERT INTO public.gerenciador_baixas_solicitadas (
        id, solicitante_id, solicitante_email, ordem_id, tipo, insumo_id,
        produto_id, operario_nome, quantidade, lote_bobina
    )
    VALUES (
        p_solicitacao_id, p_usuario_id, btrim(p_usuario_email), p_ordem_id,
        p_tipo, p_insumo_id, p_produto_id, v_operario.nome, p_quantidade,
        v_lote_bobina
    )
    ON CONFLICT (id) DO NOTHING;

    IF NOT FOUND THEN
        SELECT *
        INTO v_existente
        FROM public.gerenciador_baixas_solicitadas
        WHERE id = p_solicitacao_id;

        IF NOT FOUND
           OR v_existente.solicitante_id <> p_usuario_id
           OR v_existente.ordem_id <> p_ordem_id
           OR v_existente.tipo <> p_tipo
           OR v_existente.insumo_id <> p_insumo_id
           OR v_existente.produto_id IS DISTINCT FROM p_produto_id
           OR v_existente.operario_nome <> v_operario.nome
           OR v_existente.quantidade <> p_quantidade
           OR v_existente.lote_bobina IS DISTINCT FROM v_lote_bobina THEN
            RAISE EXCEPTION 'O identificador da solicitação já foi usado com outros dados.';
        END IF;
    END IF;

    RETURN p_solicitacao_id;
END;
$$;

REVOKE ALL ON FUNCTION public.gerenciador_solicitar_baixa(
    uuid, bigint, text, bigint, bigint, bigint, numeric, text, uuid, text
) FROM PUBLIC, anon, authenticated;
GRANT EXECUTE ON FUNCTION public.gerenciador_solicitar_baixa(
    uuid, bigint, text, bigint, bigint, bigint, numeric, text, uuid, text
) TO service_role;

NOTIFY pgrst, 'reload schema';
COMMIT;
