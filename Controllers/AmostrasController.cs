using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using fabricawebrender.Models;
using FabricaWebRender.Helpers;
using FabricaWebRender.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace fabricawebrender.Controllers;

[Authorize]
public sealed class AmostrasController : Controller
{
    private readonly AmostrasMicrobiaService _service;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AmostrasController> _logger;

    public AmostrasController(
        AmostrasMicrobiaService service,
        IConfiguration configuration,
        ILogger<AmostrasController> logger)
    {
        _service = service;
        _configuration = configuration;
        _logger = logger;
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        return View(new AmostrasLoginViewModel());
    }

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("amostras-login")]
    public async Task<IActionResult> Login(
        AmostrasLoginViewModel model,
        string? returnUrl,
        CancellationToken cancellationToken)
    {
        string? pinConfigurado = _configuration["Amostras:AccessPin"];
        if (string.IsNullOrWhiteSpace(pinConfigurado) || pinConfigurado.Length < 12)
        {
            _logger.LogError("O PIN da área de amostras não está configurado ou é muito curto.");
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                "A área de amostras ainda não está configurada no servidor.");
        }

        if (!ModelState.IsValid)
        {
            ViewData["ReturnUrl"] = returnUrl;
            return View(model);
        }

        byte[] pinEsperado = SHA256.HashData(Encoding.UTF8.GetBytes(pinConfigurado));
        byte[] pinInformado = SHA256.HashData(Encoding.UTF8.GetBytes(model.Pin));
        if (!CryptographicOperations.FixedTimeEquals(pinEsperado, pinInformado))
        {
            ModelState.AddModelError(string.Empty, "PIN incorreto.");
            ViewData["ReturnUrl"] = returnUrl;
            return View(model);
        }

        var identidade = new ClaimsIdentity(
            new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "amostras-microbia"),
                new Claim(ClaimTypes.Name, "Controle de amostras")
            },
            CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identidade),
            new AuthenticationProperties
            {
                IsPersistent = false,
                AllowRefresh = true
            });

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return LocalRedirect(returnUrl);
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Index(
        string? pesquisa = null,
        string? status = null,
        string? tipo = null,
        string? dataInicial = null,
        string? dataFinal = null,
        bool mostrarDispensadas = false,
        CancellationToken cancellationToken = default)
    {
        try
        {
            IReadOnlyList<AmostraMicrobiaItemViewModel> amostras =
                await _service.ObterAmostrasAsync(cancellationToken);
            string termo = pesquisa?.Trim() ?? string.Empty;
            string[] statusDisponiveis =
                { "Pendente", "Separada", "Enviada", "Laudo recebido", "Encerrada", "Dispensada" };
            string statusFiltro = status is not null &&
                statusDisponiveis.Contains(status, StringComparer.Ordinal)
                ? status
                : string.Empty;
            bool periodoValido = DateRangeFilter.TryParse(
                dataInicial,
                dataFinal,
                out DateOnly? dataInicio,
                out DateOnly? dataFim,
                out string? erroFiltro);
            string[] tiposDisponiveis = amostras
                .Select(item => item.Produto.Trim())
                .Where(produto => !string.IsNullOrWhiteSpace(produto))
                .Distinct(StringComparer.CurrentCultureIgnoreCase)
                .OrderBy(produto => produto, StringComparer.CurrentCultureIgnoreCase)
                .ToArray();
            string tipoFiltro = tiposDisponiveis.FirstOrDefault(
                produto => string.Equals(produto, tipo?.Trim(), StringComparison.CurrentCultureIgnoreCase))
                ?? string.Empty;
            var model = new AmostraMicrobiaPageViewModel
            {
                Pesquisa = termo,
                StatusFiltro = statusFiltro,
                TipoFiltro = tipoFiltro,
                TiposDisponiveis = tiposDisponiveis,
                DataInicial = dataInicial ?? string.Empty,
                DataFinal = dataFinal ?? string.Empty,
                ErroFiltro = erroFiltro,
                MostrarDispensadas = mostrarDispensadas,
                Mensagem = TempData["Mensagem"] as string,
                Amostras = periodoValido
                    ? amostras
                    .Where(item =>
                        mostrarDispensadas ||
                        statusFiltro == "Dispensada" ||
                        !string.Equals(item.Status, "Dispensada", StringComparison.Ordinal))
                    .Where(item =>
                        string.IsNullOrWhiteSpace(termo) ||
                        item.IdOrdem.ToString().Contains(termo, StringComparison.OrdinalIgnoreCase) ||
                        item.Lote.Contains(termo, StringComparison.OrdinalIgnoreCase))
                    .Where(item =>
                        string.IsNullOrEmpty(statusFiltro) ||
                        string.Equals(item.Status, statusFiltro, StringComparison.Ordinal))
                    .Where(item =>
                        string.IsNullOrEmpty(tipoFiltro) ||
                        string.Equals(item.Produto, tipoFiltro, StringComparison.CurrentCultureIgnoreCase))
                    .Where(item =>
                        DateRangeFilter.Contains(
                            item.DataCriacao.HasValue
                                ? DateOnly.FromDateTime(item.DataCriacao.Value)
                                : null,
                            dataInicio,
                            dataFim))
                    .ToArray()
                    : Array.Empty<AmostraMicrobiaItemViewModel>()
            };
            return View(model);
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(ex, "Configuração da área de amostras inválida.");
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                "A área de amostras não está configurada. Verifique as variáveis secretas do servidor.");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Falha ao carregar amostras do Supabase.");
            return StatusCode(
                StatusCodes.Status502BadGateway,
                "Não foi possível carregar as OPs e o acompanhamento. Tente novamente mais tarde.");
        }
        catch (System.Text.Json.JsonException ex)
        {
            _logger.LogError(ex, "O Supabase retornou dados inválidos para o controle de amostras.");
            return StatusCode(
                StatusCodes.Status502BadGateway,
                "O Supabase retornou dados inválidos para o controle de amostras.");
        }
        catch (InvalidDataException ex)
        {
            _logger.LogError(ex, "Resposta inválida ao carregar o controle de amostras.");
            return StatusCode(
                StatusCodes.Status502BadGateway,
                "A resposta recebida do banco não pôde ser lida.");
        }
        catch (TaskCanceledException ex)
        {
            _logger.LogError(ex, "Tempo limite excedido ao carregar o controle de amostras.");
            return StatusCode(
                StatusCodes.Status504GatewayTimeout,
                "A consulta excedeu o tempo limite. Tente novamente.");
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(11 * 1024 * 1024)]
    public async Task<IActionResult> Salvar(
        AtualizarAmostraMicrobiaViewModel model,
        CancellationToken cancellationToken)
    {
        if ((model.Status is "Enviada" or "Laudo recebido" or "Encerrada") &&
            model.DataEnvio is null)
        {
            ModelState.AddModelError(nameof(model.DataEnvio), "Informe a data de envio.");
        }

        if (model.DataEnvio > DateOnly.FromDateTime(DateTime.Today))
        {
            ModelState.AddModelError(nameof(model.DataEnvio), "A data de envio não pode ser futura.");
        }

        if (!ModelState.IsValid)
        {
            string camposInvalidos = string.Join(
                ", ",
                ModelState
                    .Where(item => item.Value?.Errors.Count > 0)
                    .Select(item => item.Key)
                    .Where(campo => !string.IsNullOrWhiteSpace(campo))
                    .Distinct(StringComparer.Ordinal)
                    .Take(5));
            _logger.LogWarning(
                "Acompanhamento da OP {IdOrdem} não passou na validação. Campos inválidos: {Campos}",
                model.IdOrdem,
                camposInvalidos);
            TempData["Mensagem"] = string.IsNullOrWhiteSpace(camposInvalidos)
                ? "Não foi possível salvar. Revise os campos e tente novamente."
                : $"Não foi possível salvar. Revise: {camposInvalidos}.";
            return RedirectToAction(
                nameof(Index),
                new { pesquisa = model.IdOrdem.ToString() });
        }

        try
        {
            await _service.SalvarAsync(model, model.Laudo, cancellationToken);
            TempData["Mensagem"] = $"Acompanhamento da OP {model.IdOrdem} salvo.";
            return RedirectToAction(
                nameof(Index),
                new { pesquisa = model.IdOrdem.ToString() });
        }
        catch (ArgumentException ex)
        {
            _logger.LogWarning(ex, "Dados inválidos ao salvar a amostra da OP {IdOrdem}.", model.IdOrdem);
            TempData["Mensagem"] = ex.Message;
            return RedirectToAction(
                nameof(Index),
                new { pesquisa = model.IdOrdem.ToString() });
        }
        catch (KeyNotFoundException ex)
        {
            _logger.LogWarning(ex, "OP {IdOrdem} não encontrada ao salvar amostra.", model.IdOrdem);
            return NotFound("A OP não foi encontrada no histórico sincronizado.");
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(ex, "Configuração inválida ao salvar amostra da OP {IdOrdem}.", model.IdOrdem);
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                "A área de amostras não está configurada no servidor.");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Falha ao salvar amostra da OP {IdOrdem} no Supabase.", model.IdOrdem);
            return StatusCode(
                StatusCodes.Status502BadGateway,
                "Não foi possível salvar o acompanhamento no banco. Nenhuma confirmação de gravação foi recebida.");
        }
        catch (System.Text.Json.JsonException ex)
        {
            _logger.LogError(ex, "Resposta inválida ao salvar amostra da OP {IdOrdem}.", model.IdOrdem);
            return StatusCode(
                StatusCodes.Status502BadGateway,
                "O banco retornou uma resposta inválida; verifique antes de repetir o salvamento.");
        }
        catch (TaskCanceledException ex)
        {
            _logger.LogError(ex, "Tempo limite ao salvar amostra da OP {IdOrdem}.", model.IdOrdem);
            return StatusCode(
                StatusCodes.Status504GatewayTimeout,
                "O banco não respondeu a tempo. Verifique o acompanhamento antes de tentar novamente.");
        }
    }

    [HttpGet]
    public async Task<IActionResult> BaixarLaudo(
        long idOrdem,
        CancellationToken cancellationToken)
    {
        if (idOrdem <= 0)
        {
            return BadRequest("Informe uma OP válida.");
        }

        try
        {
            byte[]? conteudo = await _service.ObterLaudoAsync(idOrdem, cancellationToken);
            return conteudo is null
                ? NotFound("Não há laudo anexado a esta OP.")
                : File(conteudo, "application/pdf", $"laudo-OP-{idOrdem}.pdf");
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(ex, "Configuração inválida ao baixar laudo da OP {IdOrdem}.", idOrdem);
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                "O armazenamento privado de laudos não está configurado.");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Falha ao baixar laudo da OP {IdOrdem}.", idOrdem);
            return StatusCode(
                StatusCodes.Status502BadGateway,
                "Não foi possível carregar o laudo privado do Supabase.");
        }
        catch (System.Text.Json.JsonException ex)
        {
            _logger.LogError(ex, "Resposta inválida ao localizar laudo da OP {IdOrdem}.", idOrdem);
            return StatusCode(
                StatusCodes.Status502BadGateway,
                "O banco retornou dados inválidos para o laudo.");
        }
        catch (InvalidDataException ex)
        {
            _logger.LogError(ex, "Resposta inválida ao baixar laudo da OP {IdOrdem}.", idOrdem);
            return StatusCode(
                StatusCodes.Status502BadGateway,
                "O arquivo do laudo não pôde ser lido.");
        }
        catch (TaskCanceledException ex)
        {
            _logger.LogError(ex, "Tempo limite ao baixar laudo da OP {IdOrdem}.", idOrdem);
            return StatusCode(
                StatusCodes.Status504GatewayTimeout,
                "O download do laudo excedeu o tempo limite.");
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction(nameof(Login));
    }
}
