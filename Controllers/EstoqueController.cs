using Microsoft.AspNetCore.Mvc;
using ClosedXML.Excel;
using System.Globalization;
using System.Text.Json;
using FabricaWebRender.Models;

namespace FabricaWebPortal.Controllers
{
    public class EstoqueController : Controller
    {
        private static readonly TimeZoneInfo FusoBrasilia =
            TimeZoneInfo.FindSystemTimeZoneById(
                OperatingSystem.IsWindows() ? "E. South America Standard Time" : "America/Sao_Paulo");

        private readonly IHttpClientFactory _httpClientFactory;

        public EstoqueController(IHttpClientFactory httpClientFactory)
        {
            _httpClientFactory = httpClientFactory;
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