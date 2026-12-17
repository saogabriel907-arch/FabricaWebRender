using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using FabricaWebRender.Helpers;

namespace FabricaWebPortal.Controllers;

public class MateriaPrimaController : Controller
{
    private const int TamanhoPaginaEstoque = 100;
    private const int TamanhoPaginaHistorico = 500;
    private static readonly TimeZoneInfo FusoBrasilia =
        TimeZoneInfo.FindSystemTimeZoneById(
            OperatingSystem.IsWindows() ? "E. South America Standard Time" : "America/Sao_Paulo");

    private readonly IHttpClientFactory _httpClientFactory;

    public MateriaPrimaController(IHttpClientFactory httpClientFactory)
    {
        _httpClientFactory = httpClientFactory;
    }

    public async Task<IActionResult> Index(
        string? pesquisa,
        string? tipo,
        string? status,
        string? dataInicial,
        string? dataFinal)
    {
        string pesquisaSelecionada = pesquisa?.Trim() ?? string.Empty;
        if (pesquisaSelecionada.Length > 100)
        {
            pesquisaSelecionada = pesquisaSelecionada[..100];
        }

        string statusSelecionado = status?.Trim().ToLowerInvariant() switch
        {
            "sem-saldo" => "sem-saldo",
            "todos" => "todos",
            _ => "com-saldo"
        };
        bool periodoValido = DateRangeFilter.TryParse(
            dataInicial,
            dataFinal,
            out DateOnly? dataInicio,
            out DateOnly? dataFim,
            out string? erroFiltro);
        var materiasPrimas = new List<MateriaPrimaViewModel>();
        var historicoPorInsumo = new Dictionary<long, HistoricoMateriaPrimaViewModel>();
        var historicoPorNome = new Dictionary<string, HistoricoMateriaPrimaViewModel>(
            StringComparer.CurrentCultureIgnoreCase);

        try
        {
            using var client = _httpClientFactory.CreateClient("Supabase");
            const string consultaBase =
                "tabela_estoque?select=id_insumo,nome,categoria,quantidade,unidade_medida,marca,lote_fabricante,atualizado_em&order=id_insumo.asc";
            int offset = 0;

            while (true)
            {
                using var response = await client.GetAsync(
                    $"{consultaBase}&limit={TamanhoPaginaEstoque}&offset={offset}");

                if (!response.IsSuccessStatusCode)
                {
                    return StatusCode(StatusCodes.Status502BadGateway,
                        "Não foi possível carregar o estoque de matérias-primas.");
                }

                using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                int registrosRecebidos = 0;
                foreach (var element in document.RootElement.EnumerateArray())
                {
                    registrosRecebidos++;
                    string categoria = GetString(element, "categoria");
                    string? categoriaMateriaPrima = NormalizarCategoriaMateriaPrima(categoria);
                    decimal quantidade = GetDecimal(element, "quantidade");

                    if (categoriaMateriaPrima is null)
                    {
                        continue;
                    }

                    materiasPrimas.Add(new MateriaPrimaViewModel
                    {
                        Id = GetInt64(element, "id_insumo"),
                        Nome = GetString(element, "nome"),
                        Categoria = categoria,
                        Quantidade = quantidade,
                        UnidadeMedida = GetString(element, "unidade_medida", "KG")
                    });
                }

                if (registrosRecebidos == 0)
                {
                    break;
                }

                offset += registrosRecebidos;
            }

            const string consultaHistorico =
                "HistoricoLeiteSoro?select=id,Insumo,DataHora,Peso,Fornecedor,Lote,DataFabricacao,DataValidade,NotaFiscal,OutrosDetalhes&order=DataHora.desc,id.desc";
            offset = 0;

            while (true)
            {
                using var response = await client.GetAsync(
                    $"{consultaHistorico}&limit={TamanhoPaginaHistorico}&offset={offset}");

                if (!response.IsSuccessStatusCode)
                {
                    return StatusCode(StatusCodes.Status502BadGateway,
                        "Não foi possível carregar o histórico de entradas de matérias-primas.");
                }

                using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                int registrosRecebidos = 0;
                foreach (var element in document.RootElement.EnumerateArray())
                {
                    registrosRecebidos++;
                    string observacoes = GetString(element, "OutrosDetalhes");
                    long insumoId = ParseId(ObterDetalhe(observacoes, "InsumoId"));
                    string nomeInsumo = GetString(element, "Insumo");
                    var entrada = new HistoricoMateriaPrimaViewModel
                    {
                        Tipo = ObterDetalhe(observacoes, "Tipo"),
                        DataEntrada = GetString(element, "DataHora", "-"),
                        Fornecedor = GetString(element, "Fornecedor", ObterDetalhe(observacoes, "Fornecedor")),
                        Lote = GetString(element, "Lote", ObterDetalhe(observacoes, "Lote")),
                        DataFabricacao = GetString(element, "DataFabricacao", ObterDetalhe(observacoes, "Fab")),
                        DataValidade = GetString(element, "DataValidade", ObterDetalhe(observacoes, "Val")),
                        NotaFiscal = GetString(element, "NotaFiscal", ObterDetalhe(observacoes, "NF"))
                    };

                    if (insumoId > 0 && !historicoPorInsumo.ContainsKey(insumoId))
                    {
                        historicoPorInsumo.Add(insumoId, entrada);
                    }

                    if (!string.IsNullOrWhiteSpace(nomeInsumo))
                    {
                        string chaveNome = NormalizarNomeInsumo(nomeInsumo);
                        if (!historicoPorNome.ContainsKey(chaveNome))
                        {
                            historicoPorNome.Add(chaveNome, entrada);
                        }
                    }
                }

                if (registrosRecebidos == 0)
                {
                    break;
                }

                offset += registrosRecebidos;
            }
        }
        catch (Exception ex)
        {
            return StatusCode(StatusCodes.Status502BadGateway,
                "Não foi possível consultar os dados de matérias-primas: " + ex.Message);
        }

        var estoqueExibido = new List<MateriaPrimaViewModel>();
        foreach (var item in materiasPrimas)
        {
            item.Tipo = NormalizarTipoMateriaPrima("-", item.Categoria) ?? "-";
            HistoricoMateriaPrimaViewModel? entrada = null;
            if (!historicoPorInsumo.TryGetValue(item.Id, out entrada))
            {
                historicoPorNome.TryGetValue(NormalizarNomeInsumo(item.Nome), out entrada);
            }

            if (entrada is not null)
            {
                string? tipoNormalizado = NormalizarTipoMateriaPrima(entrada.Tipo, item.Categoria);
                item.Tipo = tipoNormalizado ?? (entrada.Tipo == "-" ? item.Tipo : entrada.Tipo);
                item.DataEntrada = FormatarDataEntrada(entrada.DataEntrada);
                item.Fornecedor = entrada.Fornecedor;
                item.Lote = entrada.Lote;
                item.DataFabricacao = FormatarData(entrada.DataFabricacao);
                item.DataValidade = FormatarData(entrada.DataValidade);
                item.NotaFiscal = entrada.NotaFiscal;
                item.DataEntradaDate = ParseDataEntrada(entrada.DataEntrada);
            }

            estoqueExibido.Add(item);
        }

        string[] tiposDisponiveis = estoqueExibido
            .Select(item => item.Tipo)
            .Where(item => !string.IsNullOrWhiteSpace(item) && item != "-")
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(item => item, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
        string tipoSelecionado = tiposDisponiveis.FirstOrDefault(
            item => string.Equals(item, tipo?.Trim(), StringComparison.CurrentCultureIgnoreCase))
            ?? string.Empty;

        IEnumerable<MateriaPrimaViewModel> registrosFiltrados = estoqueExibido;
        if (statusSelecionado == "com-saldo")
        {
            registrosFiltrados = registrosFiltrados.Where(item => item.Quantidade > 0);
        }
        else if (statusSelecionado == "sem-saldo")
        {
            registrosFiltrados = registrosFiltrados.Where(item => item.Quantidade <= 0);
        }

        if (!string.IsNullOrEmpty(tipoSelecionado))
        {
            registrosFiltrados = registrosFiltrados.Where(
                item => string.Equals(item.Tipo, tipoSelecionado, StringComparison.CurrentCultureIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(pesquisaSelecionada))
        {
            registrosFiltrados = registrosFiltrados.Where(item =>
                CorrespondePesquisa(item, pesquisaSelecionada));
        }

        if (periodoValido)
        {
            registrosFiltrados = registrosFiltrados.Where(item =>
                DateRangeFilter.Contains(item.DataEntradaDate, dataInicio, dataFim));
        }
        else
        {
            registrosFiltrados = Enumerable.Empty<MateriaPrimaViewModel>();
        }

        return View(new MateriaPrimaPageViewModel
        {
            Registros = registrosFiltrados
                .OrderByDescending(item => item.Id)
                .ToArray(),
            TiposDisponiveis = tiposDisponiveis,
            Pesquisa = pesquisaSelecionada,
            TipoSelecionado = tipoSelecionado,
            StatusSelecionado = statusSelecionado,
            DataInicial = dataInicial ?? string.Empty,
            DataFinal = dataFinal ?? string.Empty,
            ErroFiltro = erroFiltro,
            TotalDisponivel = estoqueExibido.Count
        });
    }

    private static DateOnly? ParseDataEntrada(string value)
    {
        if (DateTimeOffset.TryParse(
            value,
            CultureInfo.GetCultureInfo("pt-BR"),
            DateTimeStyles.AllowWhiteSpaces,
            out DateTimeOffset instante))
        {
            return DateOnly.FromDateTime(instante.DateTime);
        }

        return DateTime.TryParse(
            value,
            CultureInfo.GetCultureInfo("pt-BR"),
            DateTimeStyles.AllowWhiteSpaces,
            out DateTime data)
            ? DateOnly.FromDateTime(data)
            : null;
    }

    private static bool CorrespondePesquisa(MateriaPrimaViewModel item, string pesquisa) =>
        new[]
        {
            item.Id.ToString(CultureInfo.InvariantCulture),
            item.Nome,
            item.Tipo,
            item.Categoria,
            item.Fornecedor,
            item.Lote,
            item.NotaFiscal
        }.Any(valor => valor.Contains(pesquisa, StringComparison.CurrentCultureIgnoreCase));

    private static string? NormalizarCategoriaMateriaPrima(string categoria)
    {
        string normalizada = RemoverAcentos(categoria).Trim();
        return normalizada.Equals("materia prima", StringComparison.OrdinalIgnoreCase) ||
               normalizada.Equals("leite", StringComparison.OrdinalIgnoreCase) ||
               normalizada.Equals("soro", StringComparison.OrdinalIgnoreCase) ||
               normalizada.Equals("leite desnatado", StringComparison.OrdinalIgnoreCase) ||
               normalizada.Equals("permeado", StringComparison.OrdinalIgnoreCase) ||
               normalizada.Equals("descasque", StringComparison.OrdinalIgnoreCase) ||
               string.IsNullOrWhiteSpace(normalizada)
            ? "Matéria Prima"
            : null;
    }

    private static string? NormalizarTipoMateriaPrima(string tipo, string categoria)
    {
        string valor = string.IsNullOrWhiteSpace(tipo) || tipo == "-"
            ? categoria
            : tipo;
        string normalizada = RemoverAcentos(valor).Trim();

        if (normalizada.Equals("integral", StringComparison.OrdinalIgnoreCase) ||
            normalizada.Equals("leite integral", StringComparison.OrdinalIgnoreCase))
        {
            return "Integral";
        }

        if (normalizada.Equals("instantaneo", StringComparison.OrdinalIgnoreCase) ||
            normalizada.Equals("leite instantaneo", StringComparison.OrdinalIgnoreCase))
        {
            return "Instantâneo";
        }

        if (normalizada.Equals("permeado", StringComparison.OrdinalIgnoreCase))
        {
            return "Permeado";
        }

        if (normalizada.Equals("desnatado", StringComparison.OrdinalIgnoreCase) ||
            normalizada.Equals("leite desnatado", StringComparison.OrdinalIgnoreCase))
        {
            return "Desnatado";
        }

        if (normalizada.Equals("soro", StringComparison.OrdinalIgnoreCase) ||
            normalizada.Equals("soro em po", StringComparison.OrdinalIgnoreCase))
        {
            return "Soro";
        }

        return null;
    }

    private static string FormatarData(string value)
    {
        if (value == "-")
        {
            return value;
        }
        return DateTime.TryParse(
            value,
            CultureInfo.GetCultureInfo("pt-BR"),
            DateTimeStyles.AllowWhiteSpaces,
            out DateTime data)
            ? data.ToString("dd/MM/yyyy")
            : value;
    }

    private static string FormatarDataEntrada(string value)
    {
        if (value == "-" || string.IsNullOrWhiteSpace(value))
        {
            return "-";
        }

        if (DateTimeOffset.TryParse(
            value,
            CultureInfo.GetCultureInfo("pt-BR"),
            DateTimeStyles.AllowWhiteSpaces,
            out DateTimeOffset dataHora))
        {
            return dataHora.ToString("dd/MM/yyyy", CultureInfo.GetCultureInfo("pt-BR"));
        }

        if (DateTime.TryParse(
            value,
            CultureInfo.GetCultureInfo("pt-BR"),
            DateTimeStyles.AllowWhiteSpaces,
            out DateTime data))
        {
            return data.ToString("dd/MM/yyyy", CultureInfo.GetCultureInfo("pt-BR"));
        }

        return value;
    }

    private static string GetString(JsonElement element, string property, string fallback = "")
    {
        if (!element.TryGetProperty(property, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return fallback;
        }

        string result = value.ToString().Trim();
        return string.IsNullOrWhiteSpace(result) ? fallback : result;
    }

    private static string ObterDetalhe(string observacoes, string campo)
    {
        foreach (string parte in observacoes.Split('|'))
        {
            int separador = parte.IndexOf(':');
            if (separador >= 0 &&
                parte[..separador].Trim().Equals(campo, StringComparison.OrdinalIgnoreCase))
            {
                string valor = parte[(separador + 1)..].Trim();
                return string.IsNullOrWhiteSpace(valor) ? "-" : valor;
            }
        }

        return "-";
    }

    private static long ParseId(string value)
    {
        return long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long id)
            ? id
            : 0;
    }

    private static long GetInt64(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value)) return 0;
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long number)
            ? number
            : long.TryParse(value.ToString(), out number) ? number : 0;
    }

    private static decimal GetDecimal(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return 0;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out decimal number))
        {
            return number;
        }

        return decimal.TryParse(value.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out number)
            ? number
            : 0;
    }

    private static DateTimeOffset? GetDateTimeOffset(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value) ||
            !value.TryGetDateTimeOffset(out DateTimeOffset instante))
        {
            return null;
        }

        return TimeZoneInfo.ConvertTime(instante, FusoBrasilia);
    }

    private static string RemoverAcentos(string value)
    {
        var normalized = value.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder();
        foreach (char character in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(character);
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    private static string NormalizarNomeInsumo(string nome)
    {
        string normalizado = RemoverAcentos(nome)
            .ToUpperInvariant()
            .Trim();
        return string.Join(" ",
            normalizado.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}

public sealed class MateriaPrimaViewModel
{
    public long Id { get; set; }
    public string Nome { get; set; } = string.Empty;
    public string Categoria { get; set; } = string.Empty;
    public string Tipo { get; set; } = "-";
    public decimal Quantidade { get; set; }
    public string UnidadeMedida { get; set; } = "KG";
    public DateOnly? DataEntradaDate { get; set; }
    public string Fornecedor { get; set; } = "-";
    public string Lote { get; set; } = "-";
    public string DataEntrada { get; set; } = "-";
    public string DataFabricacao { get; set; } = "-";
    public string DataValidade { get; set; } = "-";
    public string NotaFiscal { get; set; } = "-";
}

public sealed class HistoricoMateriaPrimaViewModel
{
    public string Tipo { get; set; } = "-";
    public string DataEntrada { get; set; } = "-";
    public string Fornecedor { get; set; } = "-";
    public string Lote { get; set; } = "-";
    public string DataFabricacao { get; set; } = "-";
    public string DataValidade { get; set; } = "-";
    public string NotaFiscal { get; set; } = "-";
}

public sealed class MateriaPrimaPageViewModel
{
    public IReadOnlyList<MateriaPrimaViewModel> Registros { get; init; } = Array.Empty<MateriaPrimaViewModel>();
    public IReadOnlyList<string> TiposDisponiveis { get; init; } = Array.Empty<string>();
    public string Pesquisa { get; init; } = string.Empty;
    public string TipoSelecionado { get; init; } = string.Empty;
    public int TotalDisponivel { get; init; }
    public string StatusSelecionado { get; init; } = "com-saldo";
    public string DataInicial { get; init; } = string.Empty;
    public string DataFinal { get; init; } = string.Empty;
    public string? ErroFiltro { get; init; }
}
