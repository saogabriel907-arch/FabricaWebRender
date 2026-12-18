using Microsoft.AspNetCore.Mvc;
using ClosedXML.Excel;
using System.Globalization;
using System.Text;
using System.Text.Json;
using FabricaWebRender.Models;
using FabricaWebRender.Services;

namespace FabricaWebPortal.Controllers
{
    public class EstoqueController : Controller
    {
        private static readonly TimeZoneInfo FusoBrasilia =
            TimeZoneInfo.FindSystemTimeZoneById(
                OperatingSystem.IsWindows() ? "E. South America Standard Time" : "America/Sao_Paulo");

        private readonly IHttpClientFactory _httpClientFactory;
        private readonly GerenciadorEstoqueService _gerenciadorEstoqueService;
        private readonly ILogger<EstoqueController> _logger;

        public EstoqueController(
            IHttpClientFactory httpClientFactory,
            GerenciadorEstoqueService gerenciadorEstoqueService,
            ILogger<EstoqueController> logger)
        {
            _httpClientFactory = httpClientFactory;
            _gerenciadorEstoqueService = gerenciadorEstoqueService;
            _logger = logger;
        }

        public async Task<IActionResult> Index(
            string? categoria,
            string? ordenacao,
            string? pesquisa,
            string? status,
            string? dataInicial,
            string? dataFinal,
            string? imprimir,
            string? exportar)
        {
            string? categoriaExportacao = exportar?.Trim().ToLowerInvariant();
            if (!string.IsNullOrEmpty(categoriaExportacao) &&
                categoriaExportacao is not ("bobina" or "fardo"))
            {
                return BadRequest("Selecione Bobina ou Fardo para exportar.");
            }

            string pesquisaSelecionada = pesquisa?.Trim() ?? "";
            if (pesquisaSelecionada.Length > 100)
            {
                pesquisaSelecionada = pesquisaSelecionada[..100];
            }

            string categoriaSolicitada = categoriaExportacao switch
            {
                "bobina" => "bobina",
                "fardo" => "fardo",
                _ => imprimir?.Trim().ToLowerInvariant() switch
                {
                    "bobina" => "bobina",
                    "fardo" => "fardo",
                    _ => categoria?.Trim().ToLowerInvariant() ?? string.Empty
                }
            };
            string categoriaSelecionada = categoriaSolicitada switch
            {
                "bobina" => "bobina",
                "fardo" => "fardo",
                _ => "todas"
            };
            bool modoImpressao = imprimir?.Trim().ToLowerInvariant() is "bobina" or "fardo";
            string ordenacaoSelecionada = ordenacao?.Trim().ToLowerInvariant() == "quantidade_asc"
                ? "quantidade_asc"
                : "quantidade_desc";
            string statusSelecionado = status?.Trim().ToLowerInvariant() switch
            {
                "sem-estoque" => "sem-estoque",
                "baixo" => "baixo",
                "normal" => "normal",
                _ => "todos"
            };

            if (!FabricaWebRender.Helpers.DateRangeFilter.TryParse(
                dataInicial,
                dataFinal,
                out DateOnly? dataInicio,
                out DateOnly? dataFim,
                out string? erroFiltro))
            {
                return View(new EstoquePageViewModel
                {
                    CategoriaSelecionada = categoriaSelecionada,
                    OrdenacaoSelecionada = ordenacaoSelecionada,
                    PesquisaSelecionada = pesquisaSelecionada,
                    StatusSelecionado = statusSelecionado,
                    DataInicial = dataInicial ?? string.Empty,
                    DataFinal = dataFinal ?? string.Empty,
                    ErroFiltro = erroFiltro
                });
            }

            var estoqueList = new List<InsumoEstoqueViewModel>();

            using (var client = _httpClientFactory.CreateClient("Supabase"))
            {
                var response = await client.GetAsync(
                    "tabela_estoque?select=id_insumo,nome,categoria,quantidade,unidade_medida,marca,lote_fabricante,atualizado_em,ativo");
                if (!response.IsSuccessStatusCode)
                {
                    return StatusCode(
                        StatusCodes.Status502BadGateway,
                        "Não foi possível carregar o estoque. Verifique se a categoria já foi sincronizada.");
                }

                var json = await response.Content.ReadAsStringAsync();
                using (var doc = JsonDocument.Parse(json))
                {
                    foreach (var element in doc.RootElement.EnumerateArray())
                    {
                        decimal quantidade = 0;
                        if (element.TryGetProperty("quantidade", out var q1) && q1.ValueKind != JsonValueKind.Null) quantidade = q1.GetDecimal();
                        else if (element.TryGetProperty("estoque", out var q2) && q2.ValueKind != JsonValueKind.Null) quantidade = q2.GetDecimal();
                        else if (element.TryGetProperty("peso", out var q3) && q3.ValueKind != JsonValueKind.Null) quantidade = q3.GetDecimal();

                        DateTimeOffset? atualizadoEm = null;
                        if (element.TryGetProperty("atualizado_em", out var atualizadoEmElement) &&
                            atualizadoEmElement.ValueKind == JsonValueKind.String &&
                            DateTimeOffset.TryParse(
                                atualizadoEmElement.GetString(),
                                CultureInfo.InvariantCulture,
                                DateTimeStyles.AssumeUniversal,
                                out var instanteAtualizacao))
                        {
                            atualizadoEm = TimeZoneInfo.ConvertTime(instanteAtualizacao, FusoBrasilia);
                        }

                        estoqueList.Add(new InsumoEstoqueViewModel
                        {
                            id_insumo = element.TryGetProperty("id_insumo", out var id) ? id.GetInt64() : 0,
                            nome = element.TryGetProperty("nome", out var ins) ? ins.GetString() ?? "" : "",
                            categoria = element.TryGetProperty("categoria", out var cat) ? cat.GetString() ?? "" : "",
                            quantidade = quantidade,
                            unidade_medida = element.TryGetProperty("unidade_medida", out var um) ? um.GetString() ?? "KG" : "KG",
                            marca = element.TryGetProperty("marca", out var marca) ? marca.GetString() ?? "" : "",
                            lote_fabricante = element.TryGetProperty("lote_fabricante", out var lf) ? lf.GetString() ?? "" : "",
                            atualizado_em = atualizadoEm,
                            ativo = !element.TryGetProperty("ativo", out var ativoElement) ||
                                ativoElement.ValueKind == JsonValueKind.Null ||
                                ativoElement.GetBoolean()
                        });
                    }
                }
            }

            var registrosBobinaEFardo = estoqueList
                .Where(x => x.ativo &&
                         (string.Equals(x.categoria?.Trim(), "Bobina", StringComparison.OrdinalIgnoreCase)
                         || string.Equals(x.categoria?.Trim(), "Fardo", StringComparison.OrdinalIgnoreCase)));

            if (categoriaSelecionada != "todas")
            {
                string categoriaFiltro = categoriaSelecionada;
                registrosBobinaEFardo = registrosBobinaEFardo.Where(
                    x => string.Equals(x.categoria?.Trim(), categoriaFiltro, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(pesquisaSelecionada))
            {
                registrosBobinaEFardo = registrosBobinaEFardo.Where(x =>
                    x.nome.Contains(pesquisaSelecionada, StringComparison.OrdinalIgnoreCase) ||
                    x.marca.Contains(pesquisaSelecionada, StringComparison.OrdinalIgnoreCase) ||
                    x.lote_fabricante.Contains(pesquisaSelecionada, StringComparison.OrdinalIgnoreCase));
            }

            registrosBobinaEFardo = registrosBobinaEFardo.Where(item =>
            {
                bool statusCorresponde = statusSelecionado switch
                {
                    "sem-estoque" => item.quantidade <= 0,
                    "baixo" => item.quantidade > 0 && item.quantidade <= 10,
                    "normal" => item.quantidade > 10,
                    _ => true
                };
                DateOnly? dataAtualizacao = item.atualizado_em.HasValue
                    ? DateOnly.FromDateTime(item.atualizado_em.Value.DateTime)
                    : null;

                return statusCorresponde &&
                    FabricaWebRender.Helpers.DateRangeFilter.Contains(dataAtualizacao, dataInicio, dataFim);
            });

            var registrosOrdenados = ordenacaoSelecionada == "quantidade_asc"
                ? registrosBobinaEFardo.OrderBy(x => x.quantidade).ThenBy(x => x.nome, StringComparer.CurrentCultureIgnoreCase)
                : registrosBobinaEFardo.OrderByDescending(x => x.quantidade).ThenBy(x => x.nome, StringComparer.CurrentCultureIgnoreCase);
            List<InsumoEstoqueViewModel> registros = registrosOrdenados.ToList();

            if (categoriaExportacao is "bobina" or "fardo")
            {
                byte[] arquivo = CriarPlanilhaEstoque(registros);
                string nomeCategoria = categoriaExportacao == "bobina" ? "Bobinas" : "Fardos";
                return File(
                    arquivo,
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                    $"Relatorio_Estoque_{nomeCategoria}_{DateTime.Today:yyyyMMdd}.xlsx");
            }

            return View(new EstoquePageViewModel
            {
                Registros = registros,
                CategoriaSelecionada = categoriaSelecionada,
                OrdenacaoSelecionada = ordenacaoSelecionada,
                PesquisaSelecionada = pesquisaSelecionada,
                StatusSelecionado = statusSelecionado,
                DataInicial = dataInicial ?? string.Empty,
                DataFinal = dataFinal ?? string.Empty,
                Imprimir = modoImpressao
            });
        }

        [HttpGet]
        public async Task<IActionResult> ConsumoMensal(
            int? mes,
            int? ano,
            string? categoria,
            CancellationToken cancellationToken)
        {
            int mesSelecionado = mes ?? DateTime.Today.Month;
            int anoSelecionado = ano ?? DateTime.Today.Year;
            string categoriaSelecionada = categoria ?? "Todos";
            if (!ValidarFiltroConsumo(mesSelecionado, anoSelecionado, categoriaSelecionada))
            {
                return BadRequest("Mês, ano ou categoria do relatório inválidos.");
            }

            try
            {
                return View(await _gerenciadorEstoqueService.ObterConsumoMensalAsync(
                    mesSelecionado,
                    anoSelecionado,
                    categoriaSelecionada,
                    cancellationToken));
            }
            catch (InvalidOperationException ex)
            {
                _logger.LogError(ex, "Configuração inválida ao carregar o painel público de consumo.");
                return StatusCode(StatusCodes.Status503ServiceUnavailable, "O relatório de consumo não está configurado.");
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError(ex, "Falha ao carregar o painel público de consumo.");
                return StatusCode(StatusCodes.Status502BadGateway, "Não foi possível carregar o relatório de consumo.");
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "Resposta inválida ao carregar o painel público de consumo.");
                return StatusCode(StatusCodes.Status502BadGateway, "O serviço de dados retornou informações inválidas.");
            }
            catch (InvalidDataException ex)
            {
                _logger.LogError(ex, "Dados inválidos ao carregar o painel público de consumo.");
                return StatusCode(StatusCodes.Status502BadGateway, "O serviço de dados retornou informações inválidas.");
            }
            catch (TaskCanceledException ex)
            {
                _logger.LogError(ex, "A consulta do painel público de consumo excedeu o tempo limite.");
                return StatusCode(StatusCodes.Status504GatewayTimeout, "A consulta do relatório excedeu o tempo limite.");
            }
        }

        [HttpGet]
        public async Task<IActionResult> ExportarConsumoMensal(
            int mes,
            int ano,
            string categoria,
            CancellationToken cancellationToken)
        {
            if (!ValidarFiltroConsumo(mes, ano, categoria))
            {
                return BadRequest("Mês, ano ou categoria do relatório inválidos.");
            }

            try
            {
                GerenciadorConsumoMensalPageViewModel relatorio =
                    await _gerenciadorEstoqueService.ObterConsumoMensalAsync(
                        mes,
                        ano,
                        categoria,
                        cancellationToken);
                using var workbook = new XLWorkbook();
                var planilha = workbook.Worksheets.Add("Consumo mensal");
                string[] cabecalhos = { "Insumo", "Categoria", "Quantidade consumida", "Unidade", "Movimentações" };
                for (int coluna = 0; coluna < cabecalhos.Length; coluna++)
                {
                    planilha.Cell(1, coluna + 1).Value = cabecalhos[coluna];
                }

                for (int indice = 0; indice < relatorio.Itens.Count; indice++)
                {
                    GerenciadorConsumoMensalViewModel item = relatorio.Itens[indice];
                    int linha = indice + 2;
                    planilha.Cell(linha, 1).Value = item.Insumo;
                    planilha.Cell(linha, 2).Value = item.Categoria;
                    planilha.Cell(linha, 3).Value = item.Quantidade;
                    planilha.Cell(linha, 4).Value = item.Unidade;
                    planilha.Cell(linha, 5).Value = item.Movimentacoes;
                }

                planilha.Range(1, 1, 1, cabecalhos.Length).Style.Font.Bold = true;
                planilha.SheetView.FreezeRows(1);
                planilha.Column(3).Style.NumberFormat.Format = "#,##0.00";
                planilha.Columns().AdjustToContents();
                using var stream = new MemoryStream();
                workbook.SaveAs(stream);
                return File(
                    stream.ToArray(),
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                    $"Consumo_{ano}_{mes:D2}_{categoria}.xlsx");
            }
            catch (InvalidOperationException ex)
            {
                _logger.LogError(ex, "Configuração inválida ao exportar o painel público de consumo.");
                return StatusCode(StatusCodes.Status503ServiceUnavailable, "O relatório de consumo não está configurado.");
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError(ex, "Falha ao exportar o painel público de consumo.");
                return StatusCode(StatusCodes.Status502BadGateway, "Não foi possível exportar o relatório de consumo.");
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "Resposta inválida ao exportar o painel público de consumo.");
                return StatusCode(StatusCodes.Status502BadGateway, "O serviço de dados retornou informações inválidas.");
            }
            catch (InvalidDataException ex)
            {
                _logger.LogError(ex, "Dados inválidos ao exportar o painel público de consumo.");
                return StatusCode(StatusCodes.Status502BadGateway, "O serviço de dados retornou informações inválidas.");
            }
            catch (TaskCanceledException ex)
            {
                _logger.LogError(ex, "A exportação do painel público de consumo excedeu o tempo limite.");
                return StatusCode(StatusCodes.Status504GatewayTimeout, "A exportação excedeu o tempo limite.");
            }
        }

        private static bool ValidarFiltroConsumo(int mes, int ano, string categoria) =>
            mes is >= 1 and <= 12 &&
            ano is >= 2000 and <= 2100 &&
            categoria is "Todos" or "Bobinas" or "Fardos" or "MateriaPrima";

        private static byte[] CriarPlanilhaEstoque(IReadOnlyList<InsumoEstoqueViewModel> registros)
        {
            using var workbook = new XLWorkbook();
            var planilha = workbook.Worksheets.Add("Estoque");
            string[] cabecalhos = { "Insumo", "Tipo", "Marca", "Lote", "Quantidade", "Unidade", "Última atualização" };

            for (int coluna = 0; coluna < cabecalhos.Length; coluna++)
            {
                planilha.Cell(1, coluna + 1).Value = cabecalhos[coluna];
            }

            for (int indice = 0; indice < registros.Count; indice++)
            {
                InsumoEstoqueViewModel item = registros[indice];
                int linha = indice + 2;
                planilha.Cell(linha, 1).Value = item.nome;
                planilha.Cell(linha, 2).Value = item.categoria;
                planilha.Cell(linha, 3).Value = item.marca;
                planilha.Cell(linha, 4).Value = item.lote_fabricante;
                planilha.Cell(linha, 5).Value = item.quantidade;
                planilha.Cell(linha, 6).Value = item.unidade_medida;
                if (item.atualizado_em.HasValue)
                {
                    planilha.Cell(linha, 7).Value = item.atualizado_em.Value.DateTime;
                }
            }

            planilha.Range(1, 1, 1, cabecalhos.Length).Style.Font.Bold = true;
            planilha.SheetView.FreezeRows(1);
            planilha.Column(5).Style.NumberFormat.Format = "#,##0.00";
            planilha.Column(7).Style.DateFormat.Format = "dd/mm/yyyy hh:mm";
            planilha.Columns().AdjustToContents();

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            return stream.ToArray();
        }
    }
}