using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FabricaWebRender.Models;

namespace FabricaWebRender.Services;

public sealed class GerenciadorEstoqueService
{
    private const int TamanhoPaginaConsultaLote = 500;
    private static readonly TimeZoneInfo FusoBrasilia =
        TimeZoneInfo.FindSystemTimeZoneById(
            OperatingSystem.IsWindows() ? "E. South America Standard Time" : "America/Sao_Paulo");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;

    public GerenciadorEstoqueService(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration)
    {
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
    }

    public async Task<GerenciadorPageViewModel> ObterPainelAsync(
        Guid usuarioId,
        string usuarioEmail,
        string? mensagem = null,
        string? erro = null,
        string? lote = null,
        CancellationToken cancellationToken = default)
    {
        using HttpClient client = CriarClienteAdmin();
        InsumoDto[] insumos = await ObterJsonAsync<InsumoDto[]>(
            client,
            "tabela_estoque?select=id_insumo,nome,categoria,quantidade,unidade_medida,estoque_minimo,ativo&order=nome.asc&limit=2000",
            cancellationToken);
        OrdemDto[] ordens = await ObterJsonAsync<OrdemDto[]>(
            client,
            "rastreabilidade_ordens?select=id_ordem,lote,status,data_criacao,produtos&order=id_ordem.desc&limit=1000",
            cancellationToken);
        MovimentacaoDto[] movimentosLote = string.IsNullOrWhiteSpace(lote)
            ? Array.Empty<MovimentacaoDto>()
            : await ObterMovimentacoesLoteAsync(client, lote.Trim(), cancellationToken);
        Dictionary<long, string> statusPorOrdem = ordens
            .ToDictionary(ordem => ordem.IdOrdem, ordem => ordem.Status ?? string.Empty);
        OperarioDto[] operarios = await ObterJsonAsync<OperarioDto[]>(
            client,
            "gerenciador_operarios?select=id_operario,id_sqlserver,nome,cargo,setor,ativo&order=nome.asc&limit=1000",
            cancellationToken);
        HistoricoEntradaDto[] historicoEntradas = await ObterJsonAsync<HistoricoEntradaDto[]>(
            client,
            "HistoricoLeiteSoro?select=id,Insumo,DataHora,Peso,Fornecedor,Lote,DataFabricacao,DataValidade,NotaFiscal,Sif,OutrosDetalhes&order=DataHora.desc,id.desc&limit=100",
            cancellationToken);
        ReagenteLaboratorioDto[] reagentesLaboratorio = await ObterJsonAsync<ReagenteLaboratorioDto[]>(
            client,
            "gerenciador_reagentes?select=id_insumo_lab,nome,categoria,lote,data_fabricacao,data_validade,data_abertura,quantidade_estoque,unidade_medida,estoque_minimo,ativo&order=nome.asc&limit=1000",
            cancellationToken);
        MovimentacaoDto[] baixas = await ObterJsonAsync<MovimentacaoDto[]>(
            client,
            "rastreabilidade_movimentacoes?select=id_movimentacao,id_ordem,lote_ordem,insumo,categoria,quantidade_consumida,unidade_medida,operario,data_movimentacao&order=data_movimentacao.desc,id_movimentacao.desc&limit=100",
            cancellationToken);
        SolicitacaoBaixaDto[] solicitacoes = await ObterJsonAsync<SolicitacaoBaixaDto[]>(
            client,
            $"gerenciador_baixas_solicitadas?select=id,ordem_id,tipo,insumo_id,operario_nome,quantidade,status,id_movimentacao,erro,criada_em&solicitante_id=eq.{usuarioId:D}&order=criada_em.desc&limit=20",
            cancellationToken);
        SolicitacaoOperacaoDto[] solicitacoesOperacoes = await ObterJsonAsync<SolicitacaoOperacaoDto[]>(
            client,
            $"gerenciador_operacoes_solicitadas?select=id,operacao,payload,status,resultado,erro,criada_em&solicitante_id=eq.{usuarioId:D}&order=criada_em.desc&limit=30",
            cancellationToken);
        Dictionary<long, InsumoDto> insumosPorId = insumos.ToDictionary(item => item.IdInsumo);

        return new GerenciadorPageViewModel
        {
            Insumos = insumos
                .Select(item => new GerenciadorInsumoViewModel
                {
                    Id = item.IdInsumo,
                    Nome = item.Nome ?? string.Empty,
                    Categoria = item.Categoria ?? string.Empty,
                    Quantidade = item.Quantidade,
                    Unidade = item.UnidadeMedida ?? string.Empty,
                    EstoqueMinimo = item.EstoqueMinimo,
                    Ativo = item.Ativo
                })
                .ToArray(),
            OrdensAbertas = ordens
                .Where(ordem => string.Equals(ordem.Status, "Em Aberto", StringComparison.OrdinalIgnoreCase))
                .Select(ordem => new GerenciadorOrdemViewModel
                {
                    Id = ordem.IdOrdem,
                    Lote = ordem.Lote ?? string.Empty,
                    Status = ordem.Status ?? string.Empty,
                    DataCriacao = ordem.DataCriacao,
                    Produtos = ordem.Produtos
                        .Select(produto => new GerenciadorProdutoOrdemViewModel
                        {
                            Id = produto.IdInsumo,
                            Nome = produto.Nome ?? string.Empty,
                            QuantidadeFardos = produto.QuantidadeFardos
                        })
                        .ToArray()
                })
                .ToArray(),
            Ordens = ordens
                .Select(ordem => new GerenciadorOrdemViewModel
                {
                    Id = ordem.IdOrdem,
                    Lote = ordem.Lote ?? string.Empty,
                    Status = ordem.Status ?? string.Empty,
                    DataCriacao = ordem.DataCriacao,
                    Produtos = ordem.Produtos
                        .Select(produto => new GerenciadorProdutoOrdemViewModel
                        {
                            Id = produto.IdInsumo,
                            Nome = produto.Nome ?? string.Empty,
                            QuantidadeFardos = produto.QuantidadeFardos
                        })
                        .ToArray()
                })
                .ToArray(),
            ProdutosAcabados = insumos
                .Where(item => item.Ativo &&
                    string.Equals(item.Categoria, "Produto Acabado", StringComparison.OrdinalIgnoreCase))
                .Select(item => new GerenciadorInsumoViewModel
                {
                    Id = item.IdInsumo,
                    Nome = item.Nome ?? string.Empty,
                    Categoria = item.Categoria ?? string.Empty,
                    Quantidade = item.Quantidade,
                    Unidade = item.UnidadeMedida ?? string.Empty,
                    EstoqueMinimo = item.EstoqueMinimo,
                    Ativo = item.Ativo
                })
                .ToArray(),
            Operarios = operarios
                .Select(item => new GerenciadorOperarioViewModel
                {
                    Id = item.IdOperario,
                    IdSqlServer = item.IdSqlServer,
                    Nome = item.Nome ?? string.Empty,
                    Cargo = item.Cargo ?? string.Empty,
                    Setor = item.Setor ?? string.Empty,
                    Ativo = item.Ativo
                })
                .ToArray(),
            BaixasRecentes = baixas
                .Select(item => new GerenciadorMovimentacaoViewModel
                {
                    Id = item.IdMovimentacao,
                    IdOrdem = item.IdOrdem,
                    LoteOrdem = item.LoteOrdem ?? string.Empty,
                    Insumo = item.Insumo ?? string.Empty,
                    Categoria = item.Categoria ?? string.Empty,
                    Quantidade = item.QuantidadeConsumida,
                    Unidade = item.UnidadeMedida ?? string.Empty,
                    Operario = item.Operario ?? string.Empty,
                    LoteBobina = item.LoteBobina ?? string.Empty,
                    DataMovimentacao = item.DataMovimentacao
                })
                .ToArray(),
            HistoricoEntradas = historicoEntradas
                .Select(item => new GerenciadorHistoricoEntradaViewModel
                {
                    Id = item.Id,
                    InsumoId = long.TryParse(LerDetalhe(item.OutrosDetalhes, "InsumoId"), out long insumoId)
                        ? insumoId
                        : null,
                    Insumo = item.Insumo ?? string.Empty,
                    Tipo = LerDetalhe(item.OutrosDetalhes, "Tipo") ??
                        (item.OutrosDetalhes?.Contains("Remessa manual", StringComparison.OrdinalIgnoreCase) == true
                            ? "Entrada genérica"
                            : string.Empty),
                    DataHora = item.DataHora,
                    Peso = item.Peso,
                    Fornecedor = item.Fornecedor ?? string.Empty,
                    Lote = item.Lote ?? LerDetalhe(item.OutrosDetalhes, "Lote") ?? string.Empty,
                    NotaFiscal = item.NotaFiscal ?? LerDetalhe(item.OutrosDetalhes, "NF") ?? string.Empty,
                    Sif = item.Sif ?? LerDetalhe(item.OutrosDetalhes, "SIF") ?? string.Empty,
                    DataFabricacao = item.DataFabricacao ?? LerDetalhe(item.OutrosDetalhes, "Fab") ?? string.Empty,
                    DataValidade = item.DataValidade ?? LerDetalhe(item.OutrosDetalhes, "Val") ?? string.Empty,
                    Detalhes = item.OutrosDetalhes ?? string.Empty
                })
                .ToArray(),
            ReagentesLaboratorio = reagentesLaboratorio
                .Select(item => new GerenciadorReagenteLaboratorioViewModel
                {
                    Id = item.IdInsumoLaboratorio,
                    Nome = item.Nome ?? string.Empty,
                    Categoria = item.Categoria ?? string.Empty,
                    Lote = item.Lote ?? string.Empty,
                    DataFabricacao = item.DataFabricacao,
                    DataValidade = item.DataValidade,
                    DataAbertura = item.DataAbertura,
                    Quantidade = item.QuantidadeEstoque,
                    UnidadeMedida = item.UnidadeMedida ?? string.Empty,
                    EstoqueMinimo = item.EstoqueMinimo,
                    Ativo = item.Ativo
                })
                .ToArray(),
            ResultadoConsultaLote = movimentosLote
                .GroupBy(item => new
                {
                    item.IdOrdem,
                    item.LoteOrdem,
                    item.Categoria,
                    item.Insumo,
                    item.LoteBobina,
                    item.UnidadeMedida,
                    item.Operario
                })
                .Select(grupo => new GerenciadorConsultaLoteViewModel
                {
                    IdOrdem = grupo.Key.IdOrdem,
                    LoteOrdem = grupo.Key.LoteOrdem ?? string.Empty,
                    StatusOrdem = grupo.Key.IdOrdem.HasValue &&
                        statusPorOrdem.TryGetValue(grupo.Key.IdOrdem.Value, out string? status)
                            ? status
                            : string.Empty,
                    Categoria = grupo.Key.Categoria ?? string.Empty,
                    Insumo = grupo.Key.Insumo ?? string.Empty,
                    LoteBobina = grupo.Key.LoteBobina ?? string.Empty,
                    Quantidade = grupo.Sum(item => item.QuantidadeConsumida),
                    Unidade = grupo.Key.UnidadeMedida ?? string.Empty,
                    Operario = grupo.Key.Operario ?? string.Empty
                })
                .ToArray(),
            ConsultaLote = lote?.Trim() ?? string.Empty,
            PodeEscrever = PodeEscrever(usuarioEmail),
            PodeRegistrarBaixa = PodeRegistrarBaixa(usuarioEmail),
            SolicitacoesOperacoes = solicitacoesOperacoes
                .Select(item => new GerenciadorSolicitacaoOperacaoViewModel
                {
                    Id = item.Id,
                    Operacao = item.Operacao ?? string.Empty,
                    Status = item.Status ?? string.Empty,
                    ResumoSolicitado = CriarResumoSolicitacao(
                        item.Operacao ?? string.Empty,
                        item.Payload,
                        insumosPorId),
                    Resultado = item.Resultado?.GetRawText() ?? string.Empty,
                    Erro = item.Erro ?? string.Empty,
                    CriadaEm = TimeZoneInfo.ConvertTime(item.CriadaEm, FusoBrasilia)
                })
                .ToArray(),
            SolicitacoesBaixa = solicitacoes
                .Select(item => new GerenciadorSolicitacaoBaixaViewModel
                {
                    Id = item.Id,
                    OrdemId = item.OrdemId,
                    Tipo = item.Tipo ?? string.Empty,
                    InsumoId = item.InsumoId,
                    Operario = item.OperarioNome ?? string.Empty,
                    Quantidade = item.Quantidade,
                    Status = item.Status ?? string.Empty,
                    IdMovimentacao = item.IdMovimentacao,
                    Erro = item.Erro ?? string.Empty,
                    CriadaEm = TimeZoneInfo.ConvertTime(item.CriadaEm, FusoBrasilia)
                })
                .ToArray(),
            Mensagem = mensagem,
            Erro = erro
        };
    }

    private static string CriarResumoSolicitacao(
        string operacao,
        JsonElement? payload,
        IReadOnlyDictionary<long, InsumoDto> insumosPorId)
    {
        if (!payload.HasValue || payload.Value.ValueKind != JsonValueKind.Object)
        {
            return "Dados da solicitação indisponíveis.";
        }

        JsonElement dados = payload.Value;
        if (operacao == "registrar_entrada")
        {
            long? insumoId = LerInt64Payload(dados, "insumo_id");
            InsumoDto? insumo = null;
            if (insumoId.HasValue)
            {
                insumosPorId.TryGetValue(insumoId.Value, out insumo);
            }

            string? nomeInsumoEncontrado = insumo?.Nome;
            string nomeInsumo = !string.IsNullOrWhiteSpace(nomeInsumoEncontrado)
                ? nomeInsumoEncontrado
                : insumoId.HasValue ? $"Insumo ID {insumoId.Value}" : "Insumo não identificado";
            string unidade = insumo?.UnidadeMedida ?? string.Empty;
            decimal? quantidade = LerDecimalPayload(dados, "quantidade");
            string quantidadeTexto = quantidade.HasValue
                ? quantidade.Value.ToString("N2", CultureInfo.GetCultureInfo("pt-BR"))
                : string.Empty;
            string resumoQuantidade = string.IsNullOrWhiteSpace(quantidadeTexto)
                ? string.Empty
                : $"Entrada de {quantidadeTexto} {unidade}".TrimEnd();
            return string.IsNullOrWhiteSpace(resumoQuantidade)
                ? nomeInsumo
                : $"{resumoQuantidade} — {nomeInsumo}";
        }

        string[] propriedadesImportantes =
        {
            "tipo", "nome", "categoria", "insumo_id", "ordem_id", "produto_id",
            "movimentacao_id", "quantidade", "unidade_medida", "lote", "marca",
            "fornecedor", "status", "cargo", "setor"
        };
        var partes = new List<string>();
        foreach (string propriedade in propriedadesImportantes)
        {
            if (!dados.TryGetProperty(propriedade, out JsonElement valor) ||
                valor.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            {
                continue;
            }

            string valorTexto = valor.ValueKind == JsonValueKind.String
                ? valor.GetString() ?? string.Empty
                : valor.ToString();
            if (string.IsNullOrWhiteSpace(valorTexto))
            {
                continue;
            }

            string rotulo = propriedade switch
            {
                "insumo_id" => "Insumo ID",
                "ordem_id" => "OP",
                "produto_id" => "Produto ID",
                "movimentacao_id" => "Movimento",
                "unidade_medida" => "Unidade",
                _ => CultureInfo.GetCultureInfo("pt-BR").TextInfo
                    .ToTitleCase(propriedade.Replace('_', ' '))
            };
            partes.Add($"{rotulo}: {valorTexto}");
            if (partes.Count == 5)
            {
                break;
            }
        }

        return partes.Count > 0
            ? string.Join(" · ", partes)
            : $"Solicitação: {operacao.Replace('_', ' ')}";
    }

    private static long? LerInt64Payload(JsonElement payload, string propriedade)
    {
        return payload.TryGetProperty(propriedade, out JsonElement valor) &&
            valor.ValueKind == JsonValueKind.Number &&
            valor.TryGetInt64(out long resultado)
                ? resultado
                : null;
    }

    private static decimal? LerDecimalPayload(JsonElement payload, string propriedade)
    {
        return payload.TryGetProperty(propriedade, out JsonElement valor) &&
            valor.ValueKind == JsonValueKind.Number &&
            valor.TryGetDecimal(out decimal resultado)
                ? resultado
                : null;
    }

    private async Task<MovimentacaoDto[]> ObterMovimentacoesLoteAsync(
        HttpClient client,
        string lote,
        CancellationToken cancellationToken)
    {
        string filtroLote = Uri.EscapeDataString($"*{lote}*");
        var movimentos = new List<MovimentacaoDto>();

        for (int offset = 0; ; offset += TamanhoPaginaConsultaLote)
        {
            string recurso =
                "rastreabilidade_movimentacoes?select=id_ordem,lote_ordem,categoria,insumo,lote_bobina,quantidade_consumida,unidade_medida,operario" +
                $"&lote_ordem=ilike.{filtroLote}&order=data_movimentacao.desc,id_movimentacao.desc" +
                $"&limit={TamanhoPaginaConsultaLote}&offset={offset}";
            MovimentacaoDto[] pagina = await ObterJsonAsync<MovimentacaoDto[]>(
                client,
                recurso,
                cancellationToken);
            movimentos.AddRange(pagina);
            if (pagina.Length < TamanhoPaginaConsultaLote)
            {
                return movimentos.ToArray();
            }
        }
    }

    public async Task CriarOrdemAsync(
        Guid solicitacaoId,
        GerenciadorOrdemFormViewModel ordem,
        Guid usuarioId,
        string usuarioEmail,
        CancellationToken cancellationToken = default)
    {
        await EnfileirarOperacaoAsync(
            solicitacaoId,
            "criar_ordem",
            new
            {
                lote = (ordem.Lote ?? string.Empty).Trim(),
                produto_id = ordem.ProdutoId,
                quantidade_fardos = ordem.QuantidadeFardos
            },
            usuarioId,
            usuarioEmail,
            cancellationToken);
    }

    public async Task AlterarStatusOrdemAsync(
        Guid solicitacaoId,
        long ordemId,
        string status,
        Guid usuarioId,
        string usuarioEmail,
        CancellationToken cancellationToken = default)
    {
        await EnfileirarOperacaoAsync(
            solicitacaoId,
            "alterar_status_ordem",
            new
            {
                ordem_id = ordemId,
                status
            },
            usuarioId,
            usuarioEmail,
            cancellationToken);
    }

    public async Task SalvarItemOrdemAsync(
        Guid solicitacaoId,
        GerenciadorItemOrdemFormViewModel item,
        Guid usuarioId,
        string usuarioEmail,
        CancellationToken cancellationToken = default)
    {
        await EnfileirarOperacaoAsync(
            solicitacaoId,
            "salvar_item_ordem",
            new
            {
                ordem_id = item.OrdemId,
                produto_id = item.ProdutoId,
                quantidade_fardos = item.QuantidadeFardos,
                remover = item.Remover
            },
            usuarioId,
            usuarioEmail,
            cancellationToken);
    }

    public async Task SalvarOrdemAsync(
        Guid solicitacaoId,
        GerenciadorOrdemEdicaoViewModel ordem,
        Guid usuarioId,
        string usuarioEmail,
        CancellationToken cancellationToken = default)
    {
        await EnfileirarOperacaoAsync(
            solicitacaoId,
            "salvar_ordem",
            new
            {
                ordem_id = ordem.OrdemId,
                lote = (ordem.Lote ?? string.Empty).Trim(),
                data_criacao = ordem.DataCriacao
            },
            usuarioId,
            usuarioEmail,
            cancellationToken);
    }

    public async Task SalvarHistoricoMateriaPrimaAsync(
        Guid solicitacaoId,
        GerenciadorHistoricoMateriaPrimaFormViewModel historico,
        Guid usuarioId,
        string usuarioEmail,
        CancellationToken cancellationToken = default)
    {
        await EnfileirarOperacaoAsync(
            solicitacaoId,
            "salvar_historico_materia_prima",
            new
            {
                historico_id = historico.HistoricoId,
                insumo_id = historico.InsumoId,
                nome_insumo = (historico.NomeInsumo ?? string.Empty).Trim(),
                data_entrada = historico.DataEntrada,
                quantidade = historico.Quantidade,
                tipo = (historico.Tipo ?? string.Empty).Trim(),
                fornecedor = (historico.Fornecedor ?? string.Empty).Trim(),
                lote = (historico.Lote ?? string.Empty).Trim(),
                data_fabricacao = (historico.DataFabricacao ?? string.Empty).Trim(),
                data_validade = (historico.DataValidade ?? string.Empty).Trim(),
                nota_fiscal = (historico.NotaFiscal ?? string.Empty).Trim(),
                sif = (historico.Sif ?? string.Empty).Trim()
            },
            usuarioId,
            usuarioEmail,
            cancellationToken);
    }

    public async Task SalvarReagenteLaboratorioAsync(
        Guid solicitacaoId,
        GerenciadorReagenteLaboratorioFormViewModel reagente,
        Guid usuarioId,
        string usuarioEmail,
        CancellationToken cancellationToken = default)
    {
        await EnfileirarOperacaoAsync(
            solicitacaoId,
            "salvar_reagente_lab",
            new
            {
                id = reagente.Id,
                nome = (reagente.Nome ?? string.Empty).Trim(),
                categoria = (reagente.Categoria ?? string.Empty).Trim(),
                lote = (reagente.Lote ?? string.Empty).Trim(),
                data_fabricacao = reagente.DataFabricacao,
                data_validade = reagente.DataValidade,
                data_abertura = reagente.DataAbertura,
                quantidade = reagente.Quantidade,
                unidade_medida = (reagente.UnidadeMedida ?? string.Empty).Trim(),
                estoque_minimo = reagente.EstoqueMinimo,
                ativo = reagente.Ativo
            },
            usuarioId,
            usuarioEmail,
            cancellationToken);
    }

    public async Task<GerenciadorConsumoMensalPageViewModel> ObterConsumoMensalAsync(
        int mes,
        int ano,
        string categoria,
        CancellationToken cancellationToken = default)
    {
        var inicio = new DateTime(ano, mes, 1);
        var fim = inicio.AddMonths(1);
        string filtroDataInicial = Uri.EscapeDataString(inicio.ToString("yyyy-MM-dd'T'HH:mm:ss"));
        string filtroDataFinal = Uri.EscapeDataString(fim.ToString("yyyy-MM-dd'T'HH:mm:ss"));
        using HttpClient client = CriarClienteAdmin();
        var movimentos = new List<MovimentacaoDto>();

        for (int offset = 0; ; offset += TamanhoPaginaConsultaLote)
        {
            string recurso =
                "rastreabilidade_movimentacoes?select=id_insumo,insumo,categoria,unidade_medida,quantidade_consumida" +
                $"&data_movimentacao=gte.{filtroDataInicial}&data_movimentacao=lt.{filtroDataFinal}" +
                $"&order=data_movimentacao.asc,id_movimentacao.asc&limit={TamanhoPaginaConsultaLote}&offset={offset}";
            MovimentacaoDto[] pagina = await ObterJsonAsync<MovimentacaoDto[]>(
                client,
                recurso,
                cancellationToken);
            movimentos.AddRange(pagina);
            if (pagina.Length < TamanhoPaginaConsultaLote)
            {
                break;
            }
        }

        MovimentacaoDto[] movimentosFiltrados = movimentos
            .Where(item => CategoriaCorresponde(item, categoria))
            .ToArray();
        GerenciadorConsumoMensalViewModel[] itens = movimentosFiltrados
            .GroupBy(item => new
            {
                item.IdInsumo,
                item.Insumo,
                item.Categoria,
                item.UnidadeMedida
            })
            .Select(grupo => new GerenciadorConsumoMensalViewModel
            {
                Insumo = grupo.Key.Insumo ?? string.Empty,
                Categoria = grupo.Key.Categoria ?? string.Empty,
                Unidade = grupo.Key.UnidadeMedida ?? string.Empty,
                Quantidade = grupo.Sum(item => item.QuantidadeConsumida),
                Movimentacoes = grupo.LongCount()
            })
            .OrderByDescending(item => item.Quantidade)
            .ThenBy(item => item.Insumo, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return new GerenciadorConsumoMensalPageViewModel
        {
            Mes = mes,
            Ano = ano,
            Categoria = categoria,
            TotalMovimentacoes = movimentosFiltrados.LongLength,
            Itens = itens
        };
    }

    public async Task<GerenciadorSimuladorPageViewModel> ObterSimuladorAsync(
        string modo,
        CancellationToken cancellationToken = default)
    {
        using HttpClient client = CriarClienteAdmin();
        if (modo == "regra")
        {
            IReadOnlyList<InsumoDto> insumos = await ObterTodasPaginadasAsync<InsumoDto>(
                client,
                "tabela_estoque?select=id_insumo,nome,categoria,quantidade,unidade_medida,ativo&ativo=eq.true&order=nome.asc",
                cancellationToken);
            return new GerenciadorSimuladorPageViewModel
            {
                Modo = modo,
                Itens = insumos
                    .Where(item =>
                        (item.Categoria ?? string.Empty).Contains("bobina", StringComparison.OrdinalIgnoreCase) ||
                        (item.Categoria ?? string.Empty).Contains("film", StringComparison.OrdinalIgnoreCase) ||
                        (item.Nome ?? string.Empty).Contains("film", StringComparison.OrdinalIgnoreCase))
                    .Select(item =>
                    {
                        string nome = item.Nome ?? string.Empty;
                        string nomeNormalizado = nome.ToLowerInvariant();
                        decimal gramasPorFardo = nomeNormalizado.Contains("1kg") ||
                            nomeNormalizado.Contains(" 1 kg")
                            ? 120m
                            : nomeNormalizado.Contains("200g")
                                ? 260m
                                : 175m;
                        string gramatura = gramasPorFardo switch
                        {
                            120m => "1kg (120g/fardo)",
                            260m => "200g (260g/fardo)",
                            _ => "400g (175g/fardo)"
                        };
                        decimal consumoPorFardo = gramasPorFardo / 1000m;
                        decimal estoque = item.Quantidade;
                        decimal fardos = consumoPorFardo > 0 ? estoque / consumoPorFardo : 0;
                        return new GerenciadorSimuladorResultadoViewModel
                        {
                            Insumo = nome,
                            Unidade = item.UnidadeMedida ?? string.Empty,
                            GramaturaIdentificada = gramatura,
                            ConsumoPorFardoKg = decimal.Round(consumoPorFardo, 3),
                            EstoqueAtual = decimal.Round(estoque, 2),
                            TotalFardosPossiveis = decimal.Round(fardos, 2),
                            TotalMateriaPrimaKg = decimal.Round(fardos * 10m, 2)
                        };
                    })
                    .ToArray()
            };
        }

        IReadOnlyList<InsumoDto> estoqueLocal = await ObterTodasPaginadasAsync<InsumoDto>(
            client,
            "tabela_estoque?select=id_insumo,nome,categoria,quantidade,unidade_medida,ativo&ativo=eq.true",
            cancellationToken);
        IReadOnlyList<MovimentacaoDto> movimentos = await ObterTodasPaginadasAsync<MovimentacaoDto>(
            client,
            "rastreabilidade_movimentacoes?select=id_movimentacao,id_ordem,id_insumo,insumo,categoria,quantidade_consumida,unidade_medida&order=id_movimentacao.asc",
            cancellationToken);
        Dictionary<long, InsumoDto> estoquePorId = estoqueLocal.ToDictionary(item => item.IdInsumo);
        Dictionary<long, decimal> producaoPorOrdem = movimentos
            .Where(item => item.IdOrdem.HasValue &&
                (item.Insumo ?? string.Empty).Contains("fardo", StringComparison.OrdinalIgnoreCase))
            .GroupBy(item => item.IdOrdem!.Value)
            .ToDictionary(grupo => grupo.Key, grupo => grupo.Sum(item => item.QuantidadeConsumida) * 10m);

        var consumosPorBobina = movimentos
            .Where(item => item.IdOrdem.HasValue &&
                ((item.Categoria ?? string.Empty).Contains("bobina", StringComparison.OrdinalIgnoreCase) ||
                 (item.Insumo ?? string.Empty).Contains("film", StringComparison.OrdinalIgnoreCase)))
            .GroupBy(item => new { OrdemId = item.IdOrdem!.Value, item.IdInsumo })
            .Select(grupo => new
            {
                grupo.Key.IdInsumo,
                grupo.Key.OrdemId,
                Nome = grupo.First().Insumo ?? string.Empty,
                Unidade = grupo.First().UnidadeMedida ?? string.Empty,
                Quantidade = grupo.Sum(item => item.QuantidadeConsumida)
            })
            .Where(item => producaoPorOrdem.ContainsKey(item.OrdemId))
            .GroupBy(item => item.IdInsumo);

        return new GerenciadorSimuladorPageViewModel
        {
            Modo = "medias",
            Itens = consumosPorBobina
                .Select(grupo =>
                {
                    decimal kgMateriaPrima = grupo.Sum(item => producaoPorOrdem[item.OrdemId]);
                    decimal consumoBobina = grupo.Sum(item => item.Quantidade);
                    decimal media = kgMateriaPrima > 0 ? consumoBobina / kgMateriaPrima : 0;
                    estoquePorId.TryGetValue(grupo.Key, out InsumoDto? insumo);
                    decimal saldo = insumo?.Quantidade ?? 0;
                    return new GerenciadorSimuladorResultadoViewModel
                    {
                        Insumo = insumo?.Nome ?? grupo.First().Nome,
                        Unidade = insumo?.UnidadeMedida ?? grupo.First().Unidade,
                        EstoqueAtual = saldo,
                        MediaConsumoPorKgMateriaPrima = media > 0 ? decimal.Round(media, 4) : null,
                        MateriaPrimaPossivelKg = media > 0 ? decimal.Round(saldo / media, 2) : null
                    };
                })
                .OrderBy(item => item.Insumo)
                .ToArray()
        };
    }

    public async Task<GerenciadorRelatorioProducaoViewModel> ObterRelatorioProducaoMensalAsync(
        int mes,
        int ano,
        CancellationToken cancellationToken = default)
    {
        var inicio = new DateTime(ano, mes, 1);
        var fim = inicio.AddMonths(1);
        string filtroInicio = Uri.EscapeDataString(inicio.ToString("yyyy-MM-dd'T'HH:mm:ss"));
        string filtroFim = Uri.EscapeDataString(fim.ToString("yyyy-MM-dd'T'HH:mm:ss"));
        using HttpClient client = CriarClienteAdmin();

        OrdemDto[] ordensDoPeriodo = (await ObterTodasPaginadasAsync<OrdemDto>(
            client,
            "rastreabilidade_ordens?select=id_ordem,lote,status,data_criacao,produtos" +
            $"&data_criacao=gte.{filtroInicio}&data_criacao=lt.{filtroFim}&order=data_criacao.asc,id_ordem.asc",
            cancellationToken)).ToArray();
        MovimentacaoDto[] movimentos = (await ObterTodasPaginadasAsync<MovimentacaoDto>(
            client,
            "rastreabilidade_movimentacoes?select=id_movimentacao,data_movimentacao,id_ordem,lote_ordem,id_insumo,id_produto,insumo,categoria,unidade_medida,operario,id_historico_entrada,lote_materia_prima,quantidade_consumida,lote_bobina" +
            $"&data_movimentacao=gte.{filtroInicio}&data_movimentacao=lt.{filtroFim}&order=data_movimentacao.asc,id_movimentacao.asc",
            cancellationToken)).ToArray();

        var ordensPorId = ordensDoPeriodo.ToDictionary(ordem => ordem.IdOrdem);
        long[] idsOrdensRelacionadas = movimentos
            .Where(item => item.IdOrdem.HasValue)
            .Select(item => item.IdOrdem!.Value)
            .Where(id => !ordensPorId.ContainsKey(id))
            .Distinct()
            .ToArray();
        foreach (long[] loteIds in idsOrdensRelacionadas.Chunk(100))
        {
            string ids = string.Join(",", loteIds);
            OrdemDto[] relacionadas = await ObterJsonAsync<OrdemDto[]>(
                client,
                "rastreabilidade_ordens?select=id_ordem,lote,status&" +
                $"id_ordem={Uri.EscapeDataString($"in.({ids})")}&limit=100",
                cancellationToken);
            foreach (OrdemDto ordem in relacionadas)
            {
                ordensPorId.TryAdd(ordem.IdOrdem, ordem);
            }
        }

        long[] idsProdutos = movimentos
            .Where(item => item.IdProduto.HasValue)
            .Select(item => item.IdProduto!.Value)
            .Distinct()
            .ToArray();
        var nomesProdutos = new Dictionary<long, string>();
        foreach (long[] loteIds in idsProdutos.Chunk(100))
        {
            string ids = string.Join(",", loteIds);
            InsumoDto[] produtos = await ObterJsonAsync<InsumoDto[]>(
                client,
                "tabela_estoque?select=id_insumo,nome&" +
                $"id_insumo={Uri.EscapeDataString($"in.({ids})")}&limit=100",
                cancellationToken);
            foreach (InsumoDto produto in produtos)
            {
                nomesProdutos[produto.IdInsumo] = produto.Nome ?? string.Empty;
            }
        }

        var resumoConsumo = movimentos
            .GroupBy(item => new
            {
                item.IdOrdem,
                item.IdInsumo,
                item.Insumo,
                item.Categoria,
                item.UnidadeMedida
            })
            .Select(grupo =>
            {
                OrdemDto? ordem = grupo.Key.IdOrdem.HasValue &&
                    ordensPorId.TryGetValue(grupo.Key.IdOrdem.Value, out OrdemDto? encontrada)
                    ? encontrada
                    : null;
                return new GerenciadorConsumoPorOrdemViewModel
                {
                    Ordem = grupo.Key.IdOrdem?.ToString() ?? "Sem OP vinculada",
                    LoteOrdem = ordem?.Lote ?? grupo.First().LoteOrdem ?? string.Empty,
                    StatusOrdem = ordem?.Status ?? string.Empty,
                    InsumoId = grupo.Key.IdInsumo > 0 ? grupo.Key.IdInsumo : null,
                    Insumo = grupo.Key.Insumo ?? "Insumo não identificado",
                    Categoria = grupo.Key.Categoria ?? string.Empty,
                    Unidade = grupo.Key.UnidadeMedida ?? string.Empty,
                    Quantidade = grupo.Sum(item => item.QuantidadeConsumida),
                    QuantidadeBaixas = grupo.LongCount()
                };
            })
            .OrderBy(item => item.Ordem, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.Insumo, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var baixasDetalhadas = movimentos
            .Select(item =>
            {
                OrdemDto? ordem = item.IdOrdem.HasValue &&
                    ordensPorId.TryGetValue(item.IdOrdem.Value, out OrdemDto? encontrada)
                    ? encontrada
                    : null;
                string lote = item.LoteMateriaPrima ?? string.Empty;
                if (string.IsNullOrWhiteSpace(lote))
                {
                    lote = !string.IsNullOrWhiteSpace(item.LoteBobina)
                        ? item.LoteBobina
                        : EhMateriaPrimaRastreavel(item.Categoria)
                            ? item.IdHistoricoEntrada.HasValue
                                ? "Entrada vinculada, sem lote informado"
                                : "Sem vínculo de entrada"
                            : "-";
                }

                return new GerenciadorBaixaDetalhadaViewModel
                {
                    IdMovimentacao = item.IdMovimentacao,
                    DataMovimentacao = item.DataMovimentacao,
                    IdOrdem = item.IdOrdem,
                    LoteOrdem = ordem?.Lote ?? item.LoteOrdem ?? string.Empty,
                    StatusOrdem = ordem?.Status ?? string.Empty,
                    ProdutoAssociado = item.IdProduto.HasValue &&
                        nomesProdutos.TryGetValue(item.IdProduto.Value, out string? produto)
                            ? produto
                            : string.Empty,
                    InsumoId = item.IdInsumo > 0 ? item.IdInsumo : null,
                    Insumo = item.Insumo ?? "Insumo não identificado",
                    Categoria = item.Categoria ?? string.Empty,
                    Quantidade = item.QuantidadeConsumida,
                    Unidade = item.UnidadeMedida ?? string.Empty,
                    LoteEntradaOuBobina = lote,
                    Operario = item.Operario ?? string.Empty
                };
            })
            .ToArray();

        var producaoPlanejada = ordensDoPeriodo
            .SelectMany(ordem => ordem.Produtos.Select(produto =>
                new GerenciadorProducaoPlanejadaViewModel
                {
                    IdOrdem = ordem.IdOrdem,
                    Lote = ordem.Lote ?? string.Empty,
                    DataCriacao = ordem.DataCriacao,
                    Status = ordem.Status ?? string.Empty,
                    Produto = produto.Nome ?? string.Empty,
                    FardosPlanejados = produto.QuantidadeFardos
                }))
            .ToArray();

        return new GerenciadorRelatorioProducaoViewModel
        {
            ResumoConsumo = resumoConsumo,
            BaixasDetalhadas = baixasDetalhadas,
            ProducaoPlanejada = producaoPlanejada
        };
    }

    public async Task<IReadOnlyList<GerenciadorInsumoViewModel>> ObterEstoqueParaExportacaoAsync(
        string categoria,
        CancellationToken cancellationToken = default)
    {
        using HttpClient client = CriarClienteAdmin();
        IReadOnlyList<InsumoDto> insumos = await ObterTodasPaginadasAsync<InsumoDto>(
            client,
            "tabela_estoque?select=id_insumo,nome,categoria,quantidade,unidade_medida,estoque_minimo,ativo&ativo=eq.true&order=quantidade.desc,nome.asc",
            cancellationToken);
        return insumos
            .Where(item => item.Ativo && (categoria switch
            {
                "Bobina" => (item.Categoria ?? string.Empty).Contains("bobina", StringComparison.OrdinalIgnoreCase) ||
                    (item.Categoria ?? string.Empty).Contains("film", StringComparison.OrdinalIgnoreCase) ||
                    (item.Nome ?? string.Empty).Contains("film", StringComparison.OrdinalIgnoreCase),
                "Fardo" => (item.Categoria ?? string.Empty).Contains("fardo", StringComparison.OrdinalIgnoreCase) ||
                    (item.Nome ?? string.Empty).Contains("fardo", StringComparison.OrdinalIgnoreCase),
                _ => false
            }))
            .Select(item => new GerenciadorInsumoViewModel
            {
                Id = item.IdInsumo,
                Nome = item.Nome ?? string.Empty,
                Categoria = item.Categoria ?? string.Empty,
                Quantidade = item.Quantidade,
                Unidade = item.UnidadeMedida ?? string.Empty,
                EstoqueMinimo = item.EstoqueMinimo,
                Ativo = item.Ativo
            })
            .ToArray();
    }

    private async Task<IReadOnlyList<T>> ObterTodasPaginadasAsync<T>(
        HttpClient client,
        string recursoBase,
        CancellationToken cancellationToken)
    {
        var itens = new List<T>();
        for (int offset = 0; ; offset += TamanhoPaginaConsultaLote)
        {
            T[] pagina = await ObterJsonAsync<T[]>(
                client,
                $"{recursoBase}&limit={TamanhoPaginaConsultaLote}&offset={offset}",
                cancellationToken);
            itens.AddRange(pagina);
            if (pagina.Length < TamanhoPaginaConsultaLote)
            {
                return itens;
            }
        }
    }

    private static bool CategoriaCorresponde(MovimentacaoDto movimento, string categoria)
    {
        string categoriaInsumo = movimento.Categoria ?? string.Empty;
        string nomeInsumo = movimento.Insumo ?? string.Empty;
        return categoria switch
        {
            "Embalagens" => CategoriaCorresponde(movimento, "Bobinas") ||
                CategoriaCorresponde(movimento, "Fardos"),
            "Bobinas" => categoriaInsumo.Contains("bobina", StringComparison.OrdinalIgnoreCase) ||
                nomeInsumo.Contains("film", StringComparison.OrdinalIgnoreCase),
            "Fardos" => categoriaInsumo.Contains("fardo", StringComparison.OrdinalIgnoreCase) ||
                nomeInsumo.Contains("fardo", StringComparison.OrdinalIgnoreCase),
            "MateriaPrima" => categoriaInsumo.Contains("prima", StringComparison.OrdinalIgnoreCase) ||
                categoriaInsumo.Contains("leite", StringComparison.OrdinalIgnoreCase) ||
                categoriaInsumo.Contains("soro", StringComparison.OrdinalIgnoreCase) ||
                categoriaInsumo.Contains("permeado", StringComparison.OrdinalIgnoreCase) ||
                categoriaInsumo.Contains("descasque", StringComparison.OrdinalIgnoreCase),
            _ => true
        };
    }

    public async Task RegistrarEntradaAsync(
        Guid solicitacaoId,
        GerenciadorEntradaViewModel entrada,
        Guid usuarioId,
        string usuarioEmail,
        CancellationToken cancellationToken = default)
    {
        await EnfileirarOperacaoAsync(
            solicitacaoId,
            "registrar_entrada",
            new
            {
                insumo_id = entrada.InsumoId,
                quantidade = entrada.Quantidade,
                observacao = (entrada.Observacao ?? string.Empty).Trim()
            },
            usuarioId,
            usuarioEmail,
            cancellationToken);
    }

    public async Task SalvarOperarioAsync(
        Guid solicitacaoId,
        GerenciadorOperarioFormViewModel operario,
        Guid usuarioId,
        string usuarioEmail,
        CancellationToken cancellationToken = default)
    {
        await EnfileirarOperacaoAsync(
            solicitacaoId,
            "salvar_operario",
            new
            {
                id_sqlserver = operario.IdSqlServer,
                nome_original = (operario.NomeOriginal ?? string.Empty).Trim(),
                nome = (operario.Nome ?? string.Empty).Trim(),
                cargo = (operario.Cargo ?? string.Empty).Trim(),
                setor = operario.Setor,
                ativo = operario.Ativo
            },
            usuarioId,
            usuarioEmail,
            cancellationToken);
    }

    public async Task SalvarInsumoAsync(
        Guid solicitacaoId,
        GerenciadorInsumoFormViewModel insumo,
        Guid usuarioId,
        string usuarioEmail,
        CancellationToken cancellationToken = default)
    {
        await EnfileirarOperacaoAsync(
            solicitacaoId,
            "salvar_insumo",
            new
            {
                id = insumo.Id,
                nome = (insumo.Nome ?? string.Empty).Trim(),
                categoria = (insumo.Categoria ?? string.Empty).Trim(),
                quantidade = insumo.Quantidade,
                unidade_medida = (insumo.UnidadeMedida ?? string.Empty).Trim(),
                estoque_minimo = insumo.EstoqueMinimo,
                ativo = insumo.Ativo
            },
            usuarioId,
            usuarioEmail,
            cancellationToken);

        if (insumo.Id is long insumoId && insumoId > 0)
        {
            await AtualizarAtivoInsumoAsync(insumoId, insumo.Ativo, cancellationToken);
        }
    }

    public async Task RegistrarEntradaMateriaPrimaAsync(
        Guid solicitacaoId,
        GerenciadorMateriaPrimaViewModel entrada,
        Guid usuarioId,
        string usuarioEmail,
        CancellationToken cancellationToken = default)
    {
        await EnfileirarOperacaoAsync(
            solicitacaoId,
            "registrar_entrada_materia_prima",
            new
            {
                tipo = entrada.Tipo,
                marca = (entrada.Marca ?? string.Empty).Trim(),
                fornecedor = (entrada.Fornecedor ?? string.Empty).Trim(),
                lote = (entrada.Lote ?? string.Empty).Trim(),
                sif = (entrada.Sif ?? string.Empty).Trim(),
                nota_fiscal = (entrada.NotaFiscal ?? string.Empty).Trim(),
                data_fabricacao = entrada.DataFabricacao,
                data_validade = entrada.DataValidade,
                data_entrada = entrada.DataEntrada,
                quantidade = entrada.Quantidade
            },
            usuarioId,
            usuarioEmail,
            cancellationToken);
    }

    public async Task SolicitarBaixaAsync(
        Guid solicitacaoId,
        GerenciadorBaixaViewModel baixa,
        Guid usuarioId,
        string usuarioEmail,
        CancellationToken cancellationToken = default)
    {
        using HttpClient client = CriarClienteAdmin();
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            "rpc/gerenciador_solicitar_baixa");
        request.Content = JsonContent.Create(new
        {
            p_solicitacao_id = solicitacaoId,
            p_ordem_id = baixa.OrdemId,
            p_tipo = baixa.Tipo,
            p_insumo_id = baixa.InsumoId,
            p_produto_id = baixa.Tipo == "Fardo" ? baixa.ProdutoId : null,
            p_operario_id = baixa.OperarioId,
            p_quantidade = baixa.Quantidade,
            p_lote_bobina = baixa.LoteBobina?.Trim() ?? string.Empty,
            p_usuario_id = usuarioId,
            p_usuario_email = usuarioEmail
        });
        using HttpResponseMessage response = await client.SendAsync(request, cancellationToken);
        await GarantirSucessoAsync(response, cancellationToken);
    }

    public async Task EstornarBaixaAsync(
        Guid solicitacaoId,
        long movimentacaoId,
        Guid usuarioId,
        string usuarioEmail,
        CancellationToken cancellationToken = default)
    {
        await EnfileirarOperacaoAsync(
            solicitacaoId,
            "estornar_baixa",
            new
            {
                movimentacao_id = movimentacaoId
            },
            usuarioId,
            usuarioEmail,
            cancellationToken);
    }

    private bool PodeEscrever(string usuarioEmail)
    {
        return GerenciadorWriteAuthorization.IsAllowed(_configuration, usuarioEmail);
    }

    private bool PodeRegistrarBaixa(string usuarioEmail) => PodeEscrever(usuarioEmail);

    private async Task EnfileirarOperacaoAsync<TPayload>(
        Guid solicitacaoId,
        string operacao,
        TPayload payload,
        Guid usuarioId,
        string usuarioEmail,
        CancellationToken cancellationToken)
    {
        if (solicitacaoId == Guid.Empty)
        {
            throw new InvalidOperationException("O identificador da solicitação não é válido.");
        }

        using HttpClient client = CriarClienteAdmin();
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            "rpc/gerenciador_enfileirar_operacao");
        request.Content = JsonContent.Create(new
        {
            p_solicitacao_id = solicitacaoId,
            p_operacao = operacao,
            p_payload = payload,
            p_usuario_id = usuarioId,
            p_usuario_email = usuarioEmail
        });
        using HttpResponseMessage response = await client.SendAsync(request, cancellationToken);
        await GarantirSucessoAsync(response, cancellationToken);
    }

    private async Task AtualizarAtivoInsumoAsync(
        long insumoId,
        bool ativo,
        CancellationToken cancellationToken)
    {
        using HttpClient client = CriarClienteAdmin();
        using var request = new HttpRequestMessage(
            HttpMethod.Patch,
            $"tabela_estoque?id_insumo=eq.{insumoId}");
        request.Content = JsonContent.Create(new { ativo });
        using HttpResponseMessage response = await client.SendAsync(request, cancellationToken);
        await GarantirSucessoAsync(response, cancellationToken);
    }

    private HttpClient CriarClienteAdmin()
    {
        string? baseUrl = _configuration["Supabase:Url"];
        string? secretKey = _configuration["Supabase:ServiceRoleKey"];
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out Uri? supabaseUri) ||
            supabaseUri.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException("Supabase:Url não está configurada corretamente.");
        }

        if (string.IsNullOrWhiteSpace(secretKey))
        {
            throw new InvalidOperationException("Supabase:ServiceRoleKey não está configurada no ambiente do servidor.");
        }

        HttpClient client = _httpClientFactory.CreateClient();
        client.BaseAddress = new Uri(supabaseUri, "rest/v1/");
        client.DefaultRequestHeaders.Add("apikey", secretKey);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", secretKey);
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        client.Timeout = TimeSpan.FromSeconds(20);
        return client;
    }

    private static async Task<T> ObterJsonAsync<T>(
        HttpClient client,
        string recurso,
        CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await client.GetAsync(recurso, cancellationToken);
        await GarantirSucessoAsync(response, cancellationToken);
        await using Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        return await JsonSerializer.DeserializeAsync<T>(
                   stream,
                   JsonOptions,
                   cancellationToken)
               ?? throw new InvalidDataException("O Supabase retornou uma resposta vazia.");
    }

    private static string? LerDetalhe(string? detalhes, string campo)
    {
        if (string.IsNullOrWhiteSpace(detalhes))
        {
            return null;
        }

        string prefixo = $"{campo}:";
        foreach (string parte in detalhes.Split('|'))
        {
            string valor = parte.Trim();
            if (valor.StartsWith(prefixo, StringComparison.OrdinalIgnoreCase))
            {
                string resultado = valor[prefixo.Length..].Trim();
                return string.IsNullOrWhiteSpace(resultado) ? null : resultado;
            }
        }

        return null;
    }

    private static bool EhMateriaPrimaRastreavel(string? categoria)
    {
        string valor = categoria ?? string.Empty;
        return valor.Contains("prima", StringComparison.OrdinalIgnoreCase) ||
            valor.Contains("leite", StringComparison.OrdinalIgnoreCase) ||
            valor.Contains("soro", StringComparison.OrdinalIgnoreCase) ||
            valor.Contains("permeado", StringComparison.OrdinalIgnoreCase) ||
            valor.Contains("descasque", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task GarantirSucessoAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        string detalhe = await response.Content.ReadAsStringAsync(cancellationToken);
        if (detalhe.Length > 500)
        {
            detalhe = detalhe[..500];
        }

        throw new HttpRequestException(
            $"Supabase respondeu {(int)response.StatusCode}: {detalhe}",
            null,
            response.StatusCode);
    }

    private sealed class InsumoDto
    {
        [JsonPropertyName("id_insumo")] public long IdInsumo { get; set; }
        [JsonPropertyName("nome")] public string? Nome { get; set; }
        [JsonPropertyName("categoria")] public string? Categoria { get; set; }
        [JsonPropertyName("quantidade")] public decimal Quantidade { get; set; }
        [JsonPropertyName("unidade_medida")] public string? UnidadeMedida { get; set; }
        [JsonPropertyName("estoque_minimo")] public decimal EstoqueMinimo { get; set; }
        [JsonPropertyName("ativo")] public bool Ativo { get; set; }
    }

    private sealed class OrdemDto
    {
        [JsonPropertyName("id_ordem")] public long IdOrdem { get; set; }
        [JsonPropertyName("lote")] public string? Lote { get; set; }
        [JsonPropertyName("status")] public string? Status { get; set; }
        [JsonPropertyName("data_criacao")] public DateTime? DataCriacao { get; set; }
        [JsonPropertyName("produtos")] public List<ProdutoDto> Produtos { get; set; } = new();
    }

    private sealed class ProdutoDto
    {
        [JsonPropertyName("id_insumo")] public long IdInsumo { get; set; }
        [JsonPropertyName("nome")] public string? Nome { get; set; }
        [JsonPropertyName("quantidade_fardos")] public decimal QuantidadeFardos { get; set; }
    }

    private sealed class OperarioDto
    {
        [JsonPropertyName("id_operario")] public long IdOperario { get; set; }
        [JsonPropertyName("id_sqlserver")] public long? IdSqlServer { get; set; }
        [JsonPropertyName("nome")] public string? Nome { get; set; }
        [JsonPropertyName("cargo")] public string? Cargo { get; set; }
        [JsonPropertyName("setor")] public string? Setor { get; set; }
        [JsonPropertyName("ativo")] public bool Ativo { get; set; }
    }

    private sealed class HistoricoEntradaDto
    {
        [JsonPropertyName("id")] public long Id { get; set; }
        [JsonPropertyName("Insumo")] public string? Insumo { get; set; }
        [JsonPropertyName("DataHora")] public DateTime? DataHora { get; set; }
        [JsonPropertyName("Peso")] public decimal Peso { get; set; }
        [JsonPropertyName("Fornecedor")] public string? Fornecedor { get; set; }
        [JsonPropertyName("Lote")] public string? Lote { get; set; }
        [JsonPropertyName("DataFabricacao")] public string? DataFabricacao { get; set; }
        [JsonPropertyName("DataValidade")] public string? DataValidade { get; set; }
        [JsonPropertyName("NotaFiscal")] public string? NotaFiscal { get; set; }
        [JsonPropertyName("Sif")] public string? Sif { get; set; }
        [JsonPropertyName("OutrosDetalhes")] public string? OutrosDetalhes { get; set; }
    }

    private sealed class ReagenteLaboratorioDto
    {
        [JsonPropertyName("id_insumo_lab")] public long IdInsumoLaboratorio { get; set; }
        [JsonPropertyName("nome")] public string? Nome { get; set; }
        [JsonPropertyName("categoria")] public string? Categoria { get; set; }
        [JsonPropertyName("lote")] public string? Lote { get; set; }
        [JsonPropertyName("data_fabricacao")] public DateTime? DataFabricacao { get; set; }
        [JsonPropertyName("data_validade")] public DateTime? DataValidade { get; set; }
        [JsonPropertyName("data_abertura")] public DateTime? DataAbertura { get; set; }
        [JsonPropertyName("quantidade_estoque")] public decimal QuantidadeEstoque { get; set; }
        [JsonPropertyName("unidade_medida")] public string? UnidadeMedida { get; set; }
        [JsonPropertyName("estoque_minimo")] public decimal EstoqueMinimo { get; set; }
        [JsonPropertyName("ativo")] public bool Ativo { get; set; }
    }

    private sealed class MovimentacaoDto
    {
        [JsonPropertyName("id_movimentacao")] public long IdMovimentacao { get; set; }
        [JsonPropertyName("id_ordem")] public long? IdOrdem { get; set; }
        [JsonPropertyName("lote_ordem")] public string? LoteOrdem { get; set; }
        [JsonPropertyName("id_insumo")] public long IdInsumo { get; set; }
        [JsonPropertyName("id_produto")] public long? IdProduto { get; set; }
        [JsonPropertyName("id_historico_entrada")] public long? IdHistoricoEntrada { get; set; }
        [JsonPropertyName("insumo")] public string? Insumo { get; set; }
        [JsonPropertyName("categoria")] public string? Categoria { get; set; }
        [JsonPropertyName("lote_materia_prima")] public string? LoteMateriaPrima { get; set; }
        [JsonPropertyName("quantidade_consumida")] public decimal QuantidadeConsumida { get; set; }
        [JsonPropertyName("unidade_medida")] public string? UnidadeMedida { get; set; }
        [JsonPropertyName("operario")] public string? Operario { get; set; }
        [JsonPropertyName("lote_bobina")] public string? LoteBobina { get; set; }
        [JsonPropertyName("data_movimentacao")] public DateTime? DataMovimentacao { get; set; }
    }

    private sealed class SolicitacaoBaixaDto
    {
        public Guid Id { get; init; }
        public long OrdemId { get; init; }
        public string? Tipo { get; init; }
        public long InsumoId { get; init; }
        public string? OperarioNome { get; init; }
        public decimal Quantidade { get; init; }
        public string? Status { get; init; }
        public long? IdMovimentacao { get; init; }
        public string? Erro { get; init; }
        public DateTimeOffset CriadaEm { get; init; }
    }

    private sealed class SolicitacaoOperacaoDto
    {
        public Guid Id { get; init; }
        public string? Operacao { get; init; }
        public JsonElement? Payload { get; init; }
        public string? Status { get; init; }
        public JsonElement? Resultado { get; init; }
        public string? Erro { get; init; }
        public DateTimeOffset CriadaEm { get; init; }
    }
}
