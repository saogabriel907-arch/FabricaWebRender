using System.ComponentModel.DataAnnotations;

namespace FabricaWebRender.Models;

public sealed class GerenciadorRecuperacaoSenhaViewModel
{
    [Required]
    [EmailAddress]
    [Display(Name = "E-mail")]
    public string Email { get; set; } = string.Empty;
}

public sealed class GerenciadorDefinirSenhaViewModel
{
    [Required]
    [StringLength(8192)]
    public string AccessToken { get; set; } = string.Empty;

    [Required]
    [MinLength(8)]
    [DataType(DataType.Password)]
    [Display(Name = "Nova senha")]
    public string Senha { get; set; } = string.Empty;

    [Required]
    [Compare(nameof(Senha))]
    [DataType(DataType.Password)]
    [Display(Name = "Confirmar senha")]
    public string ConfirmacaoSenha { get; set; } = string.Empty;
}
