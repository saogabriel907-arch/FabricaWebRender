using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using fabricawebrender.Models;
using Microsoft.AspNetCore.Http;

namespace FabricaWebRender.Services;

public sealed class AmostrasMicrobiaService
{
    private const string Laboratorio = "Microbia L";
    private const string BucketLaudos = "laudos-microbia";
    private const long TamanhoMaximoLaudo = 10 * 1024 * 1024;
    private const int PageSize = 500;
    private static readonly DateOnly DataInicioControle = new(2026, 12, 3);
    private static readonly TimeZoneInfo FusoBrasilia =
        TimeZoneInfo.FindSystemTimeZoneById(
            OperatingSystem.IsWindows() ? "E. South America Standard Time" : "America/Sao_Paulo");
    private static readonly HashSet<string> StatusPermitidos = new(StringComparer.Ordinal)
    {
        "Pendente",
        "Separada",
        "Enviada",
        "Laudo recebido",
        "Encerrada",
        "Dispensada"
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;

    public AmostrasMicrobiaService(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration)
    {
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
    }

    public async Task<IReadOnlyList<AmostraMicrobiaItemViewModel>> ObterAmostrasAsync(
        CancellationToken cancellationToken = default)
    {
        using HttpClient client = CriarClienteAdmin();
        DateTime inicioControleBrasilia = DataInicioControle.ToDateTime(TimeOnly.MinValue);
        DateTime inicioControleUtc = TimeZoneInfo.ConvertTimeToUtc(
            DateTime.SpecifyKind(inicioControleBrasilia, DateTimeKind.Unspecified),
            FusoBrasilia);
        string inicioControle = inicioControleUtc.ToString(
            "yyyy-MM-dd'T'HH:mm:ss'Z'",
            System.Globalization.CultureInfo.InvariantCulture);
        List<OrdemDto> ordens = await ObterTodasAsync<OrdemDto>(
            client,
            "rastreabilidade_ordens",
            "select=id_ordem,lote,status,data_criacao,produtos",
            $"data_criacao=gte.{Uri.EscapeDataString(inicioControle)}",
            "order=data_criacao.desc,id_ordem.desc",
            cancellationToken);
        List<AmostraDto> acompanhamentos = await ObterTodasAsync<AmostraDto>(
            client,
            "amostras_microbia",
            "select=id_ordem,lote,produto,status,data_envio,data_prevista_laudo,protocolo_laboratorio,resultado,observacoes,laudo_path,updated_at",
            string.Empty,
            "order=updated_at.desc,id_ordem.desc",
            cancellationToken);

        var salvosPorOrdem = acompanhamentos
            .GroupBy(item => item.IdOrdem)
            .ToDictionary(grupo => grupo.Key, grupo => grupo.First());
        var resultado = new List<AmostraMicrobiaItemViewModel>(ordens.Count + acompanhamentos.Count);
        var idsOrdens = new HashSet<long>();

        foreach (OrdemDto ordem in ordens)
        {
            idsOrdens.Add(ordem.IdOrdem);
            salvosPorOrdem.TryGetValue(ordem.IdOrdem, out AmostraDto? salvo);
            resultado.Add(CriarItem(ordem, salvo));
        }

        foreach (AmostraDto acompanhamento in acompanhamentos)
        {
            if (idsOrdens.Add(acompanhamento.IdOrdem))
            {
                resultado.Add(CriarItem(acompanhamento));
            }
        }

        return resultado
            .OrderByDescending(item => item.DataCriacao)
            .ThenByDescending(item => item.IdOrdem)
            .ToArray();
    }

    public async Task SalvarAsync(
        AtualizarAmostraMicrobiaViewModel entrada,
        IFormFile? laudo,
        CancellationToken cancellationToken = default)
    {
        if (!StatusPermitidos.Contains(entrada.Status))
        {
            throw new ArgumentException("A situação informada não é válida.", nameof(entrada));
        }

        if ((entrada.Status is "Enviada" or "Laudo recebido" or "Encerrada") &&
            entrada.DataEnvio is null)
        {
            throw new ArgumentException("Informe a data de envio da amostra.", nameof(entrada));
        }

        using HttpClient client = CriarClienteAdmin();
        string filtroOrdem = $"?select=id_ordem,lote,produtos&id_ordem=eq.{entrada.IdOrdem}&limit=1";
        OrdemDto[] ordens = await ObterJsonAsync<OrdemDto[]>(
            client,
            $"rastreabilidade_ordens{filtroOrdem}",
            cancellationToken);

        string filtroAmostra =
            $"?select=id_ordem,lote,produto,data_prevista_laudo,laudo_path&id_ordem=eq.{entrada.IdOrdem}&limit=1";
        AmostraDto[] existentes = await ObterJsonAsync<AmostraDto[]>(
            client,
            $"amostras_microbia{filtroAmostra}",
            cancellationToken);
        AmostraDto? salvo = existentes.FirstOrDefault();
        OrdemDto? ordem = ordens.FirstOrDefault();
        if (ordem is null && salvo is null)
        {
            throw new KeyNotFoundException("A OP não foi encontrada no histórico sincronizado.");
        }

        string lote = ordem?.Lote ?? salvo?.Lote ?? string.Empty;
        string produto = ordem is null
            ? salvo?.Produto ?? string.Empty
            : string.Join(", ", ordem.Produtos
                .Select(item => item.Nome)
                .Where(nome => !string.IsNullOrWhiteSpace(nome))
                .Distinct(StringComparer.OrdinalIgnoreCase));
        string laudoPath = salvo?.LaudoPath ?? string.Empty;
        if (laudo is not null)
        {
            laudoPath = string.IsNullOrWhiteSpace(laudoPath)
                ? $"{entrada.IdOrdem}/laudo.pdf"
                : laudoPath;
            await EnviarLaudoAsync(client, laudoPath, laudo, cancellationToken);
        }

        var payload = new SalvarAmostraDto
        {
            IdOrdem = entrada.IdOrdem,
            Lote = lote,
            Produto = produto,
            Laboratorio = Laboratorio,
            Status = entrada.Status,
            DataEnvio = entrada.DataEnvio,
            DataPrevistaLaudo = entrada.DataPrevistaLaudo,
            ProtocoloLaboratorio = entrada.ProtocoloLaboratorio?.Trim() ?? string.Empty,
            Resultado = entrada.Resultado?.Trim() ?? string.Empty,
            Observacoes = entrada.Observacoes?.Trim() ?? string.Empty,
            LaudoPath = laudoPath,
            UpdatedAt = DateTimeOffset.UtcNow
        };

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            "amostras_microbia?on_conflict=id_ordem");
        request.Headers.TryAddWithoutValidation(
            "Prefer",
            "resolution=merge-duplicates,return=minimal");
        request.Content = JsonContent.Create(payload, options: JsonOptions);

        using HttpResponseMessage response = await client.SendAsync(request, cancellationToken);
        await GarantirSucessoAsync(response, cancellationToken);
    }

    public async Task<byte[]?> ObterLaudoAsync(
        long idOrdem,
        CancellationToken cancellationToken = default)
    {
        using HttpClient client = CriarClienteAdmin();
        string recurso =
            $"amostras_microbia?select=laudo_path&id_ordem=eq.{idOrdem}&limit=1";
        AmostraDto[] amostras = await ObterJsonAsync<AmostraDto[]>(
            client,
            recurso,
            cancellationToken);
        string? laudoPath = amostras.FirstOrDefault()?.LaudoPath;
        if (string.IsNullOrWhiteSpace(laudoPath))
        {
            return null;
        }

        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            CriarUriStorage(client, laudoPath));
        using HttpResponseMessage response = await client.SendAsync(request, cancellationToken);
        await GarantirSucessoAsync(response, cancellationToken);
        return await response.Content.ReadAsByteArrayAsync(cancellationToken);
    }

    private async Task EnviarLaudoAsync(
        HttpClient client,
        string laudoPath,
        IFormFile laudo,
        CancellationToken cancellationToken)
    {
        if (laudo.Length is <= 0 or > TamanhoMaximoLaudo ||
            !string.Equals(
                Path.GetExtension(laudo.FileName),
                ".pdf",
                StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Anexe um PDF de até 10 MB.", nameof(laudo));
        }

        await using var buffer = new MemoryStream((int)laudo.Length);
        await laudo.CopyToAsync(buffer, cancellationToken);
        byte[] conteudo = buffer.ToArray();
        if (conteudo.Length < 5 ||
            !conteudo.AsSpan(0, 5).SequenceEqual("%PDF-"u8))
        {
            throw new ArgumentException("O arquivo selecionado não parece ser um PDF válido.", nameof(laudo));
        }

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            CriarUriStorage(client, laudoPath));
        request.Headers.TryAddWithoutValidation("x-upsert", "true");
        request.Content = new ByteArrayContent(conteudo);
        request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");

        using HttpResponseMessage response = await client.SendAsync(request, cancellationToken);
        await GarantirSucessoAsync(response, cancellationToken);
    }

    private static Uri CriarUriStorage(HttpClient client, string laudoPath)
    {
        string caminhoCodificado = string.Join(
            "/",
            laudoPath.Split('/').Select(Uri.EscapeDataString));
        return new Uri(
            client.BaseAddress!,
            $"/storage/v1/object/{BucketLaudos}/{caminhoCodificado}");
    }

    private HttpClient CriarClienteAdmin()
    {
        string? supabaseUrl = _configuration["Supabase:Url"];
        string? serviceRoleKey = _configuration["Supabase:ServiceRoleKey"];
        if (!Uri.TryCreate(supabaseUrl, UriKind.Absolute, out Uri? baseUri) ||
            baseUri.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException("Supabase:Url não está configurada com HTTPS.");
        }

        if (string.IsNullOrWhiteSpace(serviceRoleKey))
        {
            throw new InvalidOperationException(
                "A chave administrativa do Supabase não está configurada no servidor.");
        }

        HttpClient client = _httpClientFactory.CreateClient();
        client.BaseAddress = new Uri(baseUri, "rest/v1/");
        client.DefaultRequestHeaders.TryAddWithoutValidation("apikey", serviceRoleKey);
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", serviceRoleKey);
        client.Timeout = TimeSpan.FromSeconds(20);
        return client;
    }

    private async Task<List<T>> ObterTodasAsync<T>(
        HttpClient client,
        string tabela,
        string select,
        string filtros,
        string order,
        CancellationToken cancellationToken)
    {
        var itens = new List<T>();
        for (int offset = 0; ; offset += PageSize)
        {
            string filtroConsulta = string.IsNullOrWhiteSpace(filtros) ? string.Empty : $"&{filtros}";
            string recurso = $"{tabela}?{select}{filtroConsulta}&{order}&limit={PageSize}&offset={offset}";
            T[] pagina = await ObterJsonAsync<T[]>(client, recurso, cancellationToken);
            itens.AddRange(pagina);
            if (pagina.Length < PageSize)
            {
                return itens;
            }
        }
    }

    private async Task<T> ObterJsonAsync<T>(
        HttpClient client,
        string recurso,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, recurso);
        using HttpResponseMessage response = await client.SendAsync(request, cancellationToken);
        await GarantirSucessoAsync(response, cancellationToken);
        await using Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        return await JsonSerializer.DeserializeAsync<T>(
                   stream,
                   JsonOptions,
                   cancellationToken)
               ?? throw new InvalidDataException("O Supabase retornou uma resposta vazia.");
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
            $"Supabase respondeu {(int)response.StatusCode} ({response.StatusCode}): {detalhe}",
            null,
            response.StatusCode);
    }

    private static AmostraMicrobiaItemViewModel CriarItem(OrdemDto ordem, AmostraDto? salvo) =>
        new()
        {
            IdOrdem = ordem.IdOrdem,
            Lote = ordem.Lote ?? salvo?.Lote ?? string.Empty,
            StatusOrdem = ordem.Status ?? string.Empty,
            DataCriacao = ordem.DataCriacao,
            Produto = ordem.Produtos.Count == 0
                ? salvo?.Produto ?? string.Empty
                : string.Join(", ", ordem.Produtos
                    .Select(item => item.Nome)
                    .Where(nome => !string.IsNullOrWhiteSpace(nome))
                    .Distinct(StringComparer.OrdinalIgnoreCase)),
            Status = salvo?.Status ?? "Pendente",
            DataEnvio = salvo?.DataEnvio,
            DataPrevistaLaudo = salvo?.DataPrevistaLaudo,
            ProtocoloLaboratorio = salvo?.ProtocoloLaboratorio ?? string.Empty,
            Resultado = salvo?.Resultado ?? string.Empty,
            Observacoes = salvo?.Observacoes ?? string.Empty,
            TemLaudo = !string.IsNullOrWhiteSpace(salvo?.LaudoPath),
            AcompanhamentoSalvo = salvo is not null
        };

    private static AmostraMicrobiaItemViewModel CriarItem(AmostraDto salvo) =>
        new()
        {
            IdOrdem = salvo.IdOrdem,
            Lote = salvo.Lote ?? string.Empty,
            Produto = salvo.Produto ?? string.Empty,
            Status = salvo.Status ?? "Pendente",
            DataEnvio = salvo.DataEnvio,
            DataPrevistaLaudo = salvo.DataPrevistaLaudo,
            ProtocoloLaboratorio = salvo.ProtocoloLaboratorio ?? string.Empty,
            Resultado = salvo.Resultado ?? string.Empty,
            Observacoes = salvo.Observacoes ?? string.Empty,
            TemLaudo = !string.IsNullOrWhiteSpace(salvo.LaudoPath),
            AcompanhamentoSalvo = true
        };

    private sealed class OrdemDto
    {
        public OrdemDto()
        {
        }

        [JsonPropertyName("id_ordem")]
        public long IdOrdem { get; set; }

        [JsonPropertyName("lote")]
        public string? Lote { get; set; }

        [JsonPropertyName("status")]
        public string? Status { get; set; }

        [JsonPropertyName("data_criacao")]
        public DateTime? DataCriacao { get; set; }

        [JsonPropertyName("produtos")]
        public List<ProdutoOrdemDto> Produtos { get; set; } = new();
    }

    private sealed class ProdutoOrdemDto
    {
        public ProdutoOrdemDto()
        {
        }

        [JsonPropertyName("nome")]
        public string Nome { get; set; } = string.Empty;
    }

    private sealed class AmostraDto
    {
        public AmostraDto()
        {
        }

        [JsonPropertyName("id_ordem")]
        public long IdOrdem { get; set; }

        [JsonPropertyName("lote")]
        public string? Lote { get; set; }

        [JsonPropertyName("produto")]
        public string? Produto { get; set; }

        [JsonPropertyName("status")]
        public string? Status { get; set; }

        [JsonPropertyName("data_envio")]
        public DateOnly? DataEnvio { get; set; }

        [JsonPropertyName("data_prevista_laudo")]
        public DateOnly? DataPrevistaLaudo { get; set; }

        [JsonPropertyName("protocolo_laboratorio")]
        public string? ProtocoloLaboratorio { get; set; }

        [JsonPropertyName("resultado")]
        public string? Resultado { get; set; }

        [JsonPropertyName("observacoes")]
        public string? Observacoes { get; set; }

        [JsonPropertyName("laudo_path")]
        public string? LaudoPath { get; set; }

        [JsonPropertyName("updated_at")]
        public DateTimeOffset? UpdatedAt { get; set; }
    }

    private sealed class SalvarAmostraDto
    {
        public SalvarAmostraDto()
        {
        }

        [JsonPropertyName("id_ordem")]
        public long IdOrdem { get; set; }

        [JsonPropertyName("lote")]
        public string Lote { get; set; } = string.Empty;

        [JsonPropertyName("produto")]
        public string Produto { get; set; } = string.Empty;

        [JsonPropertyName("laboratorio")]
        public string Laboratorio { get; set; } = string.Empty;

        [JsonPropertyName("status")]
        public string Status { get; set; } = string.Empty;

        [JsonPropertyName("data_envio")]
        public DateOnly? DataEnvio { get; set; }

        [JsonPropertyName("data_prevista_laudo")]
        public DateOnly? DataPrevistaLaudo { get; set; }

        [JsonPropertyName("protocolo_laboratorio")]
        public string ProtocoloLaboratorio { get; set; } = string.Empty;

        [JsonPropertyName("resultado")]
        public string Resultado { get; set; } = string.Empty;

        [JsonPropertyName("observacoes")]
        public string Observacoes { get; set; } = string.Empty;

        [JsonPropertyName("laudo_path")]
        public string LaudoPath { get; set; } = string.Empty;

        [JsonPropertyName("updated_at")]
        public DateTimeOffset UpdatedAt { get; set; }
    }
}
