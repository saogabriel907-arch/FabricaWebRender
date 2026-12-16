using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;

namespace FabricaWebRender.Services;

public sealed class GerenciadorAuthService
{
    public const string AuthenticationScheme = "GerenciadorCookie";
    public const string AccessClaim = "fabricawebrender:gerenciador";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<GerenciadorAuthService> _logger;

    public GerenciadorAuthService(
        IHttpClientFactory httpClientFactory,
        ILogger<GerenciadorAuthService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public async Task SolicitarRecuperacaoSenhaAsync(
        string email,
        string redirectTo,
        CancellationToken cancellationToken = default)
    {
        using HttpClient client = _httpClientFactory.CreateClient("SupabaseAuth");
        string requestUri = $"recover?redirect_to={Uri.EscapeDataString(redirectTo)}";
        using HttpResponseMessage response = await client.PostAsJsonAsync(
            requestUri,
            new { email },
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning(
                "Supabase Auth recusou a recuperação de senha com HTTP {StatusCode}.",
                (int)response.StatusCode);
            throw new HttpRequestException(
                $"Supabase Auth rejeitou a solicitação de recuperação de senha (HTTP {(int)response.StatusCode}).",
                null,
                response.StatusCode);
        }
    }

    public async Task<bool> AtualizarSenhaAsync(
        string accessToken,
        string senha,
        CancellationToken cancellationToken = default)
    {
        using HttpClient client = _httpClientFactory.CreateClient("SupabaseAuth");
        using var request = new HttpRequestMessage(HttpMethod.Put, "user")
        {
            Content = JsonContent.Create(new { password = senha })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using HttpResponseMessage response = await client.SendAsync(request, cancellationToken);
        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized)
        {
            return false;
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                "Supabase Auth rejeitou a atualização da senha.",
                null,
                response.StatusCode);
        }

        return true;
    }

    public async Task<ClaimsPrincipal?> AutenticarAsync(
        string email,
        string senha,
        CancellationToken cancellationToken = default)
    {
        using HttpClient client = _httpClientFactory.CreateClient("SupabaseAuth");
        using HttpResponseMessage response = await client.PostAsJsonAsync(
            "token?grant_type=password",
            new { email, password = senha },
            cancellationToken);

        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized)
        {
            return null;
        }

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogError(
                "Supabase Auth rejeitou o login do Gerenciador com status HTTP {StatusCode}.",
                (int)response.StatusCode);
            throw new HttpRequestException(
                "O serviço de autenticação não está disponível.",
                null,
                response.StatusCode);
        }

        await using Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using JsonDocument document = await JsonDocument.ParseAsync(
            stream,
            cancellationToken: cancellationToken);

        if (!document.RootElement.TryGetProperty("user", out JsonElement user) ||
            !user.TryGetProperty("id", out JsonElement idElement) ||
            !Guid.TryParse(idElement.GetString(), out Guid userId) ||
            !user.TryGetProperty("email", out JsonElement emailElement))
        {
            throw new InvalidDataException("A resposta do Supabase Auth não contém uma identidade válida.");
        }

        string authenticatedEmail = emailElement.GetString() ?? string.Empty;
        if (!HasGerenciadorRole(user))
        {
            _logger.LogWarning(
                "Uma conta autenticada sem a função Gerenciador tentou acessar a área de gestão.");
            return null;
        }

        var identity = new ClaimsIdentity(
            new[]
            {
                new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                new Claim(ClaimTypes.Name, authenticatedEmail),
                new Claim(ClaimTypes.Email, authenticatedEmail),
                new Claim(AccessClaim, "true")
            },
            AuthenticationScheme);

        return new ClaimsPrincipal(identity);
    }

    private static bool HasGerenciadorRole(JsonElement user)
    {
        if (!user.TryGetProperty("app_metadata", out JsonElement metadata) ||
            metadata.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        if (metadata.TryGetProperty("gerenciador", out JsonElement gerenciador) &&
            gerenciador.ValueKind == JsonValueKind.True)
        {
            return true;
        }

        return metadata.TryGetProperty("roles", out JsonElement roles) &&
               roles.ValueKind == JsonValueKind.Array &&
               roles.EnumerateArray().Any(role =>
                   role.ValueKind == JsonValueKind.String &&
                   string.Equals(role.GetString(), "gerenciador", StringComparison.Ordinal));
    }
}
