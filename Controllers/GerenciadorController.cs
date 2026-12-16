using System.Globalization;
using System.IO.Compression;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using FabricaWebRender.Models;
using FabricaWebRender.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FabricaWebRender.Controllers;

[Route("[controller]/[action]")]
[Authorize(Policy = "Gerenciador")]
public sealed class GerenciadorController : Controller
{
    private readonly GerenciadorAuthService _authService;
    private readonly GerenciadorEstoqueService _estoqueService;
    private readonly ILogger<GerenciadorController> _logger;
    private readonly IConfiguration _configuration;

    public GerenciadorController(
        GerenciadorAuthService authService,
        GerenciadorEstoqueService estoqueService,
        ILogger<GerenciadorController> logger,
        IConfiguration configuration)
    {
        _authService = authService;
        _estoqueService = estoqueService;
        _logger = logger;
        _configuration = configuration;
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        ViewData["Mensagem"] = TempData["Mensagem"] as string;
        return View(new GerenciadorLoginViewModel());
    }

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("gerenciador-login")]
    public async Task<IActionResult> Login(
        GerenciadorLoginViewModel model,
        string? returnUrl,
        CancellationToken cancellationToken)
    {
        ViewData["ReturnUrl"] = returnUrl;
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        try
        {
            ClaimsPrincipal? principal = await _authService.AutenticarAsync(
                model.Email.Trim(),
                model.Senha,
                cancellationToken);
            if (principal is null)
            {
                ModelState.AddModelError(string.Empty, "E-mail, senha ou permissão inválidos.");
                return View(model);
            }

            await HttpContext.SignInAsync(
                GerenciadorAuthService.AuthenticationScheme,
                principal,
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
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Não foi possível autenticar na área do Gerenciador.");
            ModelState.AddModelError(string.Empty, "Não foi possível validar o login agora. Tente novamente.");
            return View(model);
        }
        catch (InvalidDataException ex)
        {
            _logger.LogError(ex, "Resposta inválida ao autenticar na área do Gerenciador.");
            return StatusCode(
                StatusCodes.Status502BadGateway,
                "O serviço de autenticação retornou uma resposta inválida.");
        }
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult RecuperarSenha()
    {
        return View(new GerenciadorRecuperacaoSenhaViewModel());
    }

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("gerenciador-password-recovery")]
    public async Task<IActionResult> RecuperarSenha(
        GerenciadorRecuperacaoSenhaViewModel model,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        try
        {
            string? publicUrl = _configuration["Gerenciador:PublicUrl"];
            if (!Uri.TryCreate(publicUrl, UriKind.Absolute, out Uri? publicUri) ||
                publicUri.Scheme != Uri.UriSchemeHttps)
            {
                throw new InvalidOperationException("Gerenciador:PublicUrl must be an absolute HTTPS URL.");
            }

            string redirectTo = new Uri(publicUri, "/Gerenciador/Login").AbsoluteUri;
            await _authService.SolicitarRecuperacaoSenhaAsync(
                model.Email.Trim(),
                redirectTo,
                cancellationToken);
            ViewData["SolicitacaoEnviada"] = true;
            return View(model);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
        {
            _logger.LogWarning(ex, "O Supabase limitou o envio do link de recuperação.");
            ModelState.AddModelError(
                string.Empty,
                "O limite de envio de e-mails foi atingido. Aguarde antes de solicitar outro link.");
            return View(model);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Não foi possível solicitar a redefinição de senha do Gerenciador.");
            ModelState.AddModelError(string.Empty, "Não foi possível enviar o link agora. Tente novamente mais tarde.");
            return View(model);
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(ex, "Configuração inválida para recuperação de senha do Gerenciador.");
            return StatusCode(StatusCodes.Status503ServiceUnavailable, "A recuperação de senha não está configurada.");
        }
    }

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("gerenciador-password-update")]
    public async Task<IActionResult> DefinirSenha(
        GerenciadorDefinirSenhaViewModel model,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return ExibirErroRedefinicaoSenha(
                model.AccessToken,
                "Confira se o link é válido e se as senhas coincidem (mínimo de 8 caracteres).");
        }

        try
        {
            if (!await _authService.AtualizarSenhaAsync(
                    model.AccessToken,
                    model.Senha,
                    cancellationToken))
            {
                return ExibirErroRedefinicaoSenha(
                    string.Empty,
                    "Este link expirou ou não é válido. Solicite outro link de recuperação.");
            }

            TempData["Mensagem"] = "Senha atualizada. Entre com seu e-mail e a nova senha.";
            return RedirectToAction(nameof(Login));
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Não foi possível atualizar a senha do Gerenciador.");
            return ExibirErroRedefinicaoSenha(
                model.AccessToken,
                "Não foi possível atualizar a senha agora. Tente novamente.");
        }
    }

    private IActionResult ExibirErroRedefinicaoSenha(string accessToken, string mensagem)
    {
        ViewData["RedefinicaoSenhaVisivel"] = true;
        ViewData["TokenRedefinicao"] = accessToken;
        ViewData["ErroRedefinicaoSenha"] = mensagem;
        return View(nameof(Login), new GerenciadorLoginViewModel());
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? lote, CancellationToken cancellationToken)
    {
        lote = lote?.Trim();
        if (lote?.Length > 100)
        {
            TempData["Mensagem"] = "A consulta por lote aceita até 100 caracteres.";
            lote = null;
        }

        try
        {
            return View(await _estoqueService.ObterPainelAsync(
                ObterUsuarioId(),
                ObterUsuarioEmail(),
                TempData["Mensagem"] as string,
                lote: lote,
                cancellationToken: cancellationToken));
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(ex, "Configuração inválida da área de gestão.");
            return StatusCode(StatusCodes.Status503ServiceUnavailable, ex.Message);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Falha ao carregar o painel de gestão do Supabase.");
            return StatusCode(
                StatusCodes.Status502BadGateway,
                "Não foi possível carregar o painel de gestão. Verifique a configuração e tente novamente.");
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RegistrarEntrada(
        GerenciadorEntradaViewModel model,
        CancellationToken cancellationToken)
    {
        if (!VerificarPodeEscrever())
        {
            return RedirectToAction(nameof(Index));
        }

        if (model.InsumoId <= 0 || model.Quantidade <= 0)
        {
            TempData["Mensagem"] = "Selecione um insumo e informe uma quantidade maior que zero.";
            return RedirectToAction(nameof(Index));
        }

        try
        {
            await _estoqueService.RegistrarEntradaAsync(
                model.SolicitacaoId,
                model,
                ObterUsuarioId(),
                ObterUsuarioEmail(),
                cancellationToken);
            TempData["Mensagem"] = "Solicitação de entrada enviada para a fila do SyncCloud. O estado aparece em Outras solicitações recentes após a sincronização.";
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(ex, "Configuração inválida ao registrar entrada de estoque.");
            TempData["Mensagem"] = "O serviço de gestão ainda não está configurado no Render.";
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Falha ao registrar entrada do insumo {InsumoId}.", model.InsumoId);
            TempData["Mensagem"] = "Não foi possível registrar a entrada. O estoque não foi alterado.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SalvarInsumo(
        GerenciadorInsumoFormViewModel model,
        CancellationToken cancellationToken)
    {
        if (!VerificarPodeEscrever())
        {
            return RedirectToAction(nameof(Index));
        }

        if (string.IsNullOrWhiteSpace(model.Nome) ||
            model.Nome.Trim().Length > 100 ||
            string.IsNullOrWhiteSpace(model.Categoria) ||
            model.Categoria.Trim().Length > 50 ||
            string.IsNullOrWhiteSpace(model.UnidadeMedida) ||
            model.UnidadeMedida.Trim().Length > 20 ||
            model.Quantidade < 0 ||
            model.EstoqueMinimo < 0)
        {
            TempData["Mensagem"] = "Confira nome, categoria, unidade e saldos do insumo.";
            return RedirectToAction(nameof(Index));
        }

        try
        {
            await _estoqueService.SalvarInsumoAsync(
                model.SolicitacaoId,
                model,
                ObterUsuarioId(),
                ObterUsuarioEmail(),
                cancellationToken);
            TempData["Mensagem"] = "Solicitação de cadastro/alteração enviada; aguarde a confirmação no SQL Server.";
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(ex, "Configuração inválida ao salvar insumo.");
            TempData["Mensagem"] = "O serviço de gestão ainda não está configurado no Render.";
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Falha ao salvar o insumo {InsumoId}.", model.Id);
            TempData["Mensagem"] = "Não foi possível salvar o insumo. O estoque não foi alterado.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RegistrarEntradaMateriaPrima(
        GerenciadorMateriaPrimaViewModel model,
        CancellationToken cancellationToken)
    {
        if (!VerificarPodeEscrever())
        {
            return RedirectToAction(nameof(Index));
        }

        if (model.Tipo is not ("Leite Integral" or "Leite Desnatado" or "Instantâneo" or "Soro em Pó" or "Permeado") ||
            model.Quantidade <= 0 ||
            (model.DataFabricacao.HasValue && model.DataValidade.HasValue &&
             model.DataValidade.Value < model.DataFabricacao.Value))
        {
            TempData["Mensagem"] = "Confira o tipo, o peso e as datas de fabricação e validade.";
            return RedirectToAction(nameof(Index));
        }

        try
        {
            await _estoqueService.RegistrarEntradaMateriaPrimaAsync(
                model.SolicitacaoId,
                model,
                ObterUsuarioId(),
                ObterUsuarioEmail(),
                cancellationToken);
            TempData["Mensagem"] = "Solicitação de recebimento enviada; aguarde a confirmação no SQL Server.";
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(ex, "Configuração inválida ao receber matéria-prima.");
            TempData["Mensagem"] = "O serviço de gestão ainda não está configurado no Render.";
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Falha ao registrar entrada de matéria-prima.");
            TempData["Mensagem"] = "Não foi possível registrar a entrada. O estoque não foi alterado.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SalvarOperario(
        GerenciadorOperarioFormViewModel model,
        CancellationToken cancellationToken)
    {
        if (!VerificarPodeEscrever())
        {
            return RedirectToAction(nameof(Index));
        }

        if (string.IsNullOrWhiteSpace(model.Nome) ||
            model.Nome.Trim().Length > 100 ||
            (model.Cargo?.Trim().Length ?? 0) > 50 ||
            model.Setor is not ("Fardo" or "Bobina" or "Geral"))
        {
            TempData["Mensagem"] = "Informe um nome, cargo e setor válidos para o operador.";
            return RedirectToAction(nameof(Index));
        }

        try
        {
            await _estoqueService.SalvarOperarioAsync(
                model.SolicitacaoId,
                model,
                ObterUsuarioId(),
                ObterUsuarioEmail(),
                cancellationToken);
            TempData["Mensagem"] = "Solicitação de operador enviada; aguarde a confirmação no SQL Server.";
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(ex, "Configuração inválida ao salvar operador.");
            TempData["Mensagem"] = "O serviço de gestão ainda não está configurado no Render.";
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Falha ao salvar operador.");
            TempData["Mensagem"] = "Não foi possível salvar o operador.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RegistrarBaixa(
        GerenciadorBaixaViewModel model,
        CancellationToken cancellationToken)
    {
        if (!VerificarPodeEscrever())
        {
            return RedirectToAction(nameof(Index));
        }

        if (model.SolicitacaoId == Guid.Empty ||
            model.OrdemId <= 0 || model.InsumoId <= 0 ||
            model.OperarioId <= 0 || model.Quantidade <= 0 ||
            model.Tipo is not ("Fardo" or "Bobina"))
        {
            TempData["Mensagem"] = "Preencha a OP, tipo, insumo, operador e uma quantidade válida.";
            return RedirectToAction(nameof(Index));
        }

        try
        {
            await _estoqueService.SolicitarBaixaAsync(
                model.SolicitacaoId,
                model,
                ObterUsuarioId(),
                ObterUsuarioEmail(),
                cancellationToken);
            TempData["Mensagem"] = "Solicitação de baixa enviada; aguarde a confirmação no SQL Server.";
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(ex, "Configuração inválida ao registrar baixa da OP {OrdemId}.", model.OrdemId);
            TempData["Mensagem"] = "O serviço de gestão ainda não está configurado no Render.";
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Baixa recusada para a OP {OrdemId}.", model.OrdemId);
            TempData["Mensagem"] = "A baixa não foi aplicada. Confira se a OP está aberta, o operador corresponde ao setor e há saldo suficiente.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EstornarBaixa(
        Guid solicitacaoId,
        long movimentacaoId,
        CancellationToken cancellationToken)
    {
        if (!VerificarPodeEscrever())
        {
            return RedirectToAction(nameof(Index));
        }

        if (movimentacaoId <= 0)
        {
            TempData["Mensagem"] = "Selecione uma baixa válida para estornar.";
            return RedirectToAction(nameof(Index));
        }

        try
        {
            await _estoqueService.EstornarBaixaAsync(
                solicitacaoId,
                movimentacaoId,
                ObterUsuarioId(),
                ObterUsuarioEmail(),
                cancellationToken);
            TempData["Mensagem"] = "Solicitação de estorno enviada; aguarde a confirmação no SQL Server.";
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(ex, "Configuração inválida ao estornar a baixa {MovimentacaoId}.", movimentacaoId);
            TempData["Mensagem"] = "O serviço de gestão ainda não está configurado no Render.";
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Falha ao estornar a baixa {MovimentacaoId}.", movimentacaoId);
            TempData["Mensagem"] = "Não foi possível estornar a baixa. O estoque não foi alterado.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CriarOrdem(
        GerenciadorOrdemFormViewModel model,
        CancellationToken cancellationToken)
    {
        if (!VerificarPodeEscrever())
        {
            return RedirectToAction(nameof(Index));
        }

        if (string.IsNullOrWhiteSpace(model.Lote) || model.Lote.Trim().Length > 100)
        {
            TempData["Mensagem"] = "Informe um lote com até 100 caracteres.";
            return RedirectToAction(nameof(Index));
        }

        try
        {
            await _estoqueService.CriarOrdemAsync(
                model.SolicitacaoId,
                model,
                ObterUsuarioId(),
                ObterUsuarioEmail(),
                cancellationToken);
            TempData["Mensagem"] = "Solicitação de OP enviada; aguarde a confirmação no SQL Server.";
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(ex, "Configuração inválida ao criar OP.");
            TempData["Mensagem"] = "O serviço de gestão ainda não está configurado no Render.";
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Falha ao criar a OP do lote {Lote}.", model.Lote);
            TempData["Mensagem"] = "Não foi possível criar a OP.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AlterarStatusOrdem(
        Guid solicitacaoId,
        long ordemId,
        string status,
        CancellationToken cancellationToken)
    {
        if (!VerificarPodeEscrever())
        {
            return RedirectToAction(nameof(Index));
        }

        if (ordemId <= 0 || status is not ("Em Aberto" or "Finalizada"))
        {
            TempData["Mensagem"] = "Selecione uma OP e um status válidos.";
            return RedirectToAction(nameof(Index));
        }

        try
        {
            await _estoqueService.AlterarStatusOrdemAsync(
                solicitacaoId,
                ordemId,
                status,
                ObterUsuarioId(),
                ObterUsuarioEmail(),
                cancellationToken);
            TempData["Mensagem"] = "Solicitação de alteração da OP enviada; aguarde a confirmação no SQL Server.";
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(ex, "Configuração inválida ao alterar status da OP {OrdemId}.", ordemId);
            TempData["Mensagem"] = "O serviço de gestão ainda não está configurado no Render.";
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Falha ao alterar status da OP {OrdemId}.", ordemId);
            TempData["Mensagem"] = "Não foi possível alterar o status da OP.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SalvarOrdem(
        GerenciadorOrdemEdicaoViewModel model,
        CancellationToken cancellationToken)
    {
        if (!VerificarPodeEscrever())
        {
            return RedirectToAction(nameof(Index));
        }

        if (model.OrdemId <= 0 ||
            string.IsNullOrWhiteSpace(model.Lote) ||
            model.Lote.Trim().Length > 100)
        {
            TempData["Mensagem"] = "Informe uma OP válida e um lote com até 100 caracteres.";
            return RedirectToAction(nameof(Index));
        }

        try
        {
            await _estoqueService.SalvarOrdemAsync(
                model.SolicitacaoId,
                model,
                ObterUsuarioId(),
                ObterUsuarioEmail(),
                cancellationToken);
            TempData["Mensagem"] = "Solicitação de edição da OP enviada; aguarde a confirmação no SQL Server.";
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(ex, "Configuração inválida ao editar a OP {OrdemId}.", model.OrdemId);
            TempData["Mensagem"] = "O serviço de gestão ainda não está configurado no Render.";
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Falha ao editar a OP {OrdemId}.", model.OrdemId);
            TempData["Mensagem"] = "Não foi possível enviar a edição da OP.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SalvarItemOrdem(
        GerenciadorItemOrdemFormViewModel model,
        CancellationToken cancellationToken)
    {
        if (!VerificarPodeEscrever())
        {
            return RedirectToAction(nameof(Index));
        }

        if (model.OrdemId <= 0 || model.ProdutoId <= 0 ||
            (!model.Remover &&
             (model.QuantidadeFardos <= 0 ||
              model.QuantidadeFardos != decimal.Truncate(model.QuantidadeFardos))))
        {
            TempData["Mensagem"] = "Selecione uma OP e um produto e informe uma quantidade inteira de fardos maior que zero.";
            return RedirectToAction(nameof(Index));
        }

        try
        {
            await _estoqueService.SalvarItemOrdemAsync(
                model.SolicitacaoId,
                model,
                ObterUsuarioId(),
                ObterUsuarioEmail(),
                cancellationToken);
            TempData["Mensagem"] = "Solicitação de alteração do item da OP enviada; aguarde a confirmação no SQL Server.";
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(ex, "Configuração inválida ao salvar produto da OP {OrdemId}.", model.OrdemId);
            TempData["Mensagem"] = "O serviço de gestão ainda não está configurado no Render.";
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Falha ao salvar o produto {ProdutoId} na OP {OrdemId}.", model.ProdutoId, model.OrdemId);
            TempData["Mensagem"] = "Não foi possível atualizar o produto da OP.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SalvarHistoricoMateriaPrima(
        GerenciadorHistoricoMateriaPrimaFormViewModel model,
        CancellationToken cancellationToken)
    {
        if (!VerificarPodeEscrever())
        {
            return RedirectToAction(nameof(Index));
        }

        if (model.HistoricoId <= 0 ||
            model.InsumoId <= 0 ||
            string.IsNullOrWhiteSpace(model.NomeInsumo) ||
            model.NomeInsumo.Trim().Length > 100 ||
            model.Quantidade <= 0)
        {
            TempData["Mensagem"] = "Confira o registro, a matéria-prima e a quantidade informada.";
            return RedirectToAction(nameof(Index));
        }

        try
        {
            await _estoqueService.SalvarHistoricoMateriaPrimaAsync(
                model.SolicitacaoId,
                model,
                ObterUsuarioId(),
                ObterUsuarioEmail(),
                cancellationToken);
            TempData["Mensagem"] = "Solicitação de edição do histórico enviada; aguarde a confirmação no SQL Server.";
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(ex, "Configuração inválida ao editar o histórico {HistoricoId}.", model.HistoricoId);
            TempData["Mensagem"] = "O serviço de gestão ainda não está configurado no Render.";
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Falha ao editar o histórico {HistoricoId}.", model.HistoricoId);
            TempData["Mensagem"] = "Não foi possível enviar a edição do histórico.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SalvarReagenteLaboratorio(
        GerenciadorReagenteLaboratorioFormViewModel model,
        CancellationToken cancellationToken)
    {
        if (!VerificarPodeEscrever())
        {
            return RedirectToAction(nameof(Index));
        }

        if (string.IsNullOrWhiteSpace(model.Nome) ||
            model.Nome.Trim().Length > 150 ||
            string.IsNullOrWhiteSpace(model.Categoria) ||
            model.Categoria.Trim().Length > 100 ||
            (model.Lote?.Trim().Length ?? 0) > 100 ||
            string.IsNullOrWhiteSpace(model.UnidadeMedida) ||
            model.UnidadeMedida.Trim().Length > 20 ||
            model.Quantidade < 0 ||
            model.EstoqueMinimo < 0 ||
            (model.DataFabricacao.HasValue && model.DataValidade.HasValue &&
             model.DataValidade.Value < model.DataFabricacao.Value))
        {
            TempData["Mensagem"] = "Confira nome, unidade, saldos e datas do reagente.";
            return RedirectToAction(nameof(Index));
        }

        try
        {
            await _estoqueService.SalvarReagenteLaboratorioAsync(
                model.SolicitacaoId,
                model,
                ObterUsuarioId(),
                ObterUsuarioEmail(),
                cancellationToken);
            TempData["Mensagem"] = "Solicitação de reagente enviada; aguarde a confirmação no SQL Server.";
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(ex, "Configuração inválida ao salvar reagente.");
            TempData["Mensagem"] = "O serviço de gestão ainda não está configurado no Render.";
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Falha ao salvar reagente {ReagenteId}.", model.Id);
            TempData["Mensagem"] = "Não foi possível enviar as alterações do reagente.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Simulador(
        string modo,
        CancellationToken cancellationToken)
    {
        if (modo is not ("regra" or "medias"))
        {
            return BadRequest("Modo de simulação inválido.");
        }

        try
        {
            return View(await _estoqueService.ObterSimuladorAsync(modo, cancellationToken));
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(ex, "Configuração inválida ao carregar o simulador.");
            return StatusCode(StatusCodes.Status503ServiceUnavailable, ex.Message);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Falha ao carregar os dados do simulador.");
            return StatusCode(StatusCodes.Status502BadGateway, "Não foi possível carregar os dados do simulador.");
        }
    }

    [HttpGet]
    public IActionResult RelatorioProducaoMensal(int? mes, int? ano)
    {
        int mesSelecionado = mes ?? DateTime.Today.Month;
        int anoSelecionado = ano ?? DateTime.Today.Year;
        if (!ValidarPeriodo(mesSelecionado, anoSelecionado))
        {
            return BadRequest("Mês ou ano do relatório inválido.");
        }

        return View(new GerenciadorRelatorioProducaoPageViewModel
        {
            Mes = mesSelecionado,
            Ano = anoSelecionado
        });
    }

    [HttpGet]
    public async Task<IActionResult> ExportarRelatorioProducaoMensal(
        int mes,
        int ano,
        CancellationToken cancellationToken)
    {
        if (!ValidarPeriodo(mes, ano))
        {
            return BadRequest("Mês ou ano do relatório inválido.");
        }

        try
        {
            GerenciadorRelatorioProducaoViewModel relatorio =
                await _estoqueService.ObterRelatorioProducaoMensalAsync(mes, ano, cancellationToken);
            if (relatorio.ProducaoPlanejada.Count == 0 && relatorio.BaixasDetalhadas.Count == 0)
            {
                return NotFound("Não foram encontrados registros de produção ou consumo nesse período.");
            }

            using var arquivo = new MemoryStream();
            using (var zip = new ZipArchive(arquivo, ZipArchiveMode.Create, leaveOpen: true))
            {
                AdicionarCsv(zip, "Resumo_por_OP.csv",
                    new[]
                    {
                        "OP", "Lote OP", "Status atual", "ID Insumo", "Insumo",
                        "Categoria", "Unidade", "Quantidade consumida", "Número de baixas"
                    },
                    relatorio.ResumoConsumo.Select(item => new[]
                    {
                        item.Ordem,
                        item.LoteOrdem,
                        item.StatusOrdem,
                        item.InsumoId?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                        item.Insumo,
                        item.Categoria,
                        item.Unidade,
                        item.Quantidade.ToString("0.##", CultureInfo.GetCultureInfo("pt-BR")),
                        item.QuantidadeBaixas.ToString(CultureInfo.InvariantCulture)
                    }));

                AdicionarCsv(zip, "Baixas_detalhadas.csv",
                    new[]
                    {
                        "Data/Hora", "ID Movimento", "OP", "Lote OP", "Status atual da OP",
                        "Produto associado à baixa", "ID Insumo", "Insumo", "Categoria",
                        "Quantidade consumida", "Unidade", "Lote da entrada/bobina", "Operário"
                    },
                    relatorio.BaixasDetalhadas.Select(item => new[]
                    {
                        item.DataMovimentacao?.ToString("dd/MM/yyyy HH:mm", CultureInfo.GetCultureInfo("pt-BR")) ?? string.Empty,
                        item.IdMovimentacao.ToString(CultureInfo.InvariantCulture),
                        item.IdOrdem?.ToString(CultureInfo.InvariantCulture) ?? "Sem OP",
                        item.LoteOrdem,
                        item.StatusOrdem,
                        item.ProdutoAssociado,
                        item.InsumoId?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                        item.Insumo,
                        item.Categoria,
                        item.Quantidade.ToString("0.##", CultureInfo.GetCultureInfo("pt-BR")),
                        item.Unidade,
                        item.LoteEntradaOuBobina,
                        item.Operario
                    }));

                AdicionarCsv(zip, "Producao_planejada.csv",
                    new[]
                    {
                        "OP", "Lote", "Data de abertura", "Status atual", "Produto",
                        "Fardos planejados (valor atual)"
                    },
                    relatorio.ProducaoPlanejada.Select(item => new[]
                    {
                        item.IdOrdem.ToString(CultureInfo.InvariantCulture),
                        item.Lote,
                        item.DataCriacao?.ToString("dd/MM/yyyy HH:mm", CultureInfo.GetCultureInfo("pt-BR")) ?? string.Empty,
                        item.Status,
                        item.Produto,
                        item.FardosPlanejados.ToString("0.##", CultureInfo.GetCultureInfo("pt-BR"))
                    }));
            }

            return File(
                arquivo.ToArray(),
                "application/zip",
                $"Relatorio_Producao_Consumo_{mes:D2}_{ano}.zip");
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(ex, "Configuração inválida ao gerar o relatório de produção.");
            return StatusCode(StatusCodes.Status503ServiceUnavailable, "O serviço de gestão não está configurado.");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Falha ao gerar o relatório de produção.");
            return StatusCode(StatusCodes.Status502BadGateway, "Não foi possível gerar o relatório de produção.");
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "Resposta inválida ao gerar o relatório de produção.");
            return StatusCode(StatusCodes.Status502BadGateway, "O Supabase retornou dados inválidos.");
        }
        catch (InvalidDataException ex)
        {
            _logger.LogError(ex, "Dados inválidos ao gerar o relatório de produção.");
            return StatusCode(StatusCodes.Status502BadGateway, "O Supabase retornou dados inválidos.");
        }
        catch (TaskCanceledException ex)
        {
            _logger.LogError(ex, "A geração do relatório de produção excedeu o tempo limite.");
            return StatusCode(StatusCodes.Status504GatewayTimeout, "A geração do relatório excedeu o tempo limite.");
        }
    }

    [HttpGet]
    public async Task<IActionResult> ExportarEstoque(string categoria, CancellationToken cancellationToken)
    {
        if (categoria is not ("Bobina" or "Fardo"))
        {
            return BadRequest("Selecione Bobina ou Fardo para exportar.");
        }

        try
        {
            IReadOnlyList<GerenciadorInsumoViewModel> estoque =
                await _estoqueService.ObterEstoqueParaExportacaoAsync(categoria, cancellationToken);
            var linhas = estoque.Select(item => new[]
            {
                item.Nome,
                item.Quantidade.ToString("0.##", CultureInfo.GetCultureInfo("pt-BR")),
                item.Unidade
            });
            byte[] conteudo = CriarCsv(
                new[] { "Insumo", "Saldo", "Unidade" },
                linhas);
            return File(
                conteudo,
                "text/csv; charset=utf-8",
                $"Relatorio_{categoria}_{DateTime.Today:yyyyMMdd}.csv");
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(ex, "Configuração inválida ao exportar estoque de {Categoria}.", categoria);
            return StatusCode(StatusCodes.Status503ServiceUnavailable, "O serviço de gestão não está configurado.");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Falha ao exportar estoque de {Categoria}.", categoria);
            return StatusCode(StatusCodes.Status502BadGateway, "Não foi possível exportar o estoque.");
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "Resposta inválida ao exportar estoque de {Categoria}.", categoria);
            return StatusCode(StatusCodes.Status502BadGateway, "O Supabase retornou dados inválidos.");
        }
        catch (InvalidDataException ex)
        {
            _logger.LogError(ex, "Dados inválidos ao exportar estoque de {Categoria}.", categoria);
            return StatusCode(StatusCodes.Status502BadGateway, "O Supabase retornou dados inválidos.");
        }
        catch (TaskCanceledException ex)
        {
            _logger.LogError(ex, "A exportação de estoque de {Categoria} excedeu o tempo limite.", categoria);
            return StatusCode(StatusCodes.Status504GatewayTimeout, "A exportação excedeu o tempo limite.");
        }
    }

    [HttpGet]
    public async Task<IActionResult> RelatorioConsumoMensal(
        int? mes,
        int? ano,
        string? categoria,
        CancellationToken cancellationToken)
    {
        int mesSelecionado = mes ?? DateTime.Today.Month;
        int anoSelecionado = ano ?? DateTime.Today.Year;
        string categoriaSelecionada = categoria ?? "Todos";
        if (!ValidarFiltroRelatorio(mesSelecionado, anoSelecionado, categoriaSelecionada))
        {
            return BadRequest("Mês, ano ou categoria do relatório inválidos.");
        }

        try
        {
            return View(await _estoqueService.ObterConsumoMensalAsync(
                mesSelecionado,
                anoSelecionado,
                categoriaSelecionada,
                cancellationToken));
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(ex, "Configuração inválida ao carregar o relatório mensal.");
            return StatusCode(StatusCodes.Status503ServiceUnavailable, "O serviço de gestão não está configurado.");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Falha ao carregar o relatório mensal.");
            return StatusCode(StatusCodes.Status502BadGateway, "Não foi possível carregar o relatório mensal.");
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "Resposta inválida ao carregar o relatório mensal.");
            return StatusCode(StatusCodes.Status502BadGateway, "O Supabase retornou dados inválidos.");
        }
        catch (TaskCanceledException ex)
        {
            _logger.LogError(ex, "A consulta do relatório mensal excedeu o tempo limite.");
            return StatusCode(StatusCodes.Status504GatewayTimeout, "A consulta do relatório mensal excedeu o tempo limite.");
        }
    }

    [HttpGet]
    public async Task<IActionResult> ExportarConsumoMensal(
        int mes,
        int ano,
        string categoria,
        CancellationToken cancellationToken)
    {
        if (!ValidarFiltroRelatorio(mes, ano, categoria))
        {
            return BadRequest("Mês, ano ou categoria do relatório inválidos.");
        }

        try
        {
            GerenciadorConsumoMensalPageViewModel relatorio =
                await _estoqueService.ObterConsumoMensalAsync(mes, ano, categoria, cancellationToken);
            var cultura = CultureInfo.GetCultureInfo("pt-BR");
            var csv = new StringBuilder();
            csv.AppendLine("Insumo;Categoria;Quantidade;Unidade");
            foreach (GerenciadorConsumoMensalViewModel item in relatorio.Itens)
            {
                csv.Append(EscaparCsv(item.Insumo)).Append(';')
                    .Append(EscaparCsv(item.Categoria)).Append(';')
                    .Append(item.Quantidade.ToString("0.##", cultura)).Append(';')
                    .AppendLine(EscaparCsv(item.Unidade));
            }

            byte[] conteudo = new UTF8Encoding(true).GetBytes(csv.ToString());
            return File(
                conteudo,
                "text/csv; charset=utf-8",
                $"Consumo_{ano}_{mes:D2}_{categoria}.csv");
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(ex, "Configuração inválida ao exportar o relatório mensal.");
            return StatusCode(StatusCodes.Status503ServiceUnavailable, "O serviço de gestão não está configurado.");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Falha ao exportar o relatório mensal.");
            return StatusCode(StatusCodes.Status502BadGateway, "Não foi possível exportar o relatório mensal.");
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "Resposta inválida ao exportar o relatório mensal.");
            return StatusCode(StatusCodes.Status502BadGateway, "O Supabase retornou dados inválidos.");
        }
        catch (TaskCanceledException ex)
        {
            _logger.LogError(ex, "A exportação do relatório mensal excedeu o tempo limite.");
            return StatusCode(StatusCodes.Status504GatewayTimeout, "A exportação excedeu o tempo limite.");
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Sair()
    {
        await HttpContext.SignOutAsync(GerenciadorAuthService.AuthenticationScheme);
        return RedirectToAction(nameof(Login));
    }

    private Guid ObterUsuarioId()
    {
        string? value = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(value, out Guid userId)
            ? userId
            : throw new InvalidOperationException("A sessão autenticada não contém um identificador válido.");
    }

    private string ObterUsuarioEmail() =>
        User.FindFirstValue(ClaimTypes.Email)
        ?? throw new InvalidOperationException("A sessão autenticada não contém um e-mail.");

    private bool VerificarPodeEscrever()
    {
        if (GerenciadorWriteAuthorization.IsAllowed(_configuration, ObterUsuarioEmail()))
        {
            return true;
        }

        TempData["Mensagem"] =
            "As gravações estão desativadas para esta conta. As solicitações devem ser habilitadas somente após validar o SyncCloud.";
        return false;
    }

    private static bool ValidarFiltroRelatorio(int mes, int ano, string categoria) =>
        mes is >= 1 and <= 12 &&
        ano is >= 2000 and <= 2100 &&
        categoria is "Todos" or "Bobinas" or "Fardos" or "MateriaPrima";

    private static string EscaparCsv(string value)
    {
        string texto = value.Replace("\"", "\"\"", StringComparison.Ordinal);
        return texto.Contains(';') || texto.Contains('"') || texto.Contains('\n') || texto.Contains('\r')
            ? $"\"{texto}\""
            : texto;
    }

    private static byte[] CriarCsv(string[] cabecalhos, IEnumerable<string[]> linhas)
    {
        var csv = new StringBuilder();
        csv.AppendLine(string.Join(";", cabecalhos.Select(EscaparCsv)));
        foreach (string[] linha in linhas)
        {
            csv.AppendLine(string.Join(";", linha.Select(EscaparCsv)));
        }

        return new UTF8Encoding(true).GetBytes(csv.ToString());
    }

    private static void AdicionarCsv(
        ZipArchive arquivo,
        string nome,
        string[] cabecalhos,
        IEnumerable<string[]> linhas)
    {
        ZipArchiveEntry entry = arquivo.CreateEntry(nome, CompressionLevel.Optimal);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(true));
        writer.WriteLine(string.Join(";", cabecalhos.Select(EscaparCsv)));
        foreach (string[] linha in linhas)
        {
            writer.WriteLine(string.Join(";", linha.Select(EscaparCsv)));
        }
    }

    private static bool ValidarPeriodo(int mes, int ano) =>
        mes is >= 1 and <= 12 &&
        ano is >= 2000 and <= 2100;
}
