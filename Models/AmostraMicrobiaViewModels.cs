using System.ComponentModel.DataAnnotations;

namespace fabricawebrender.Models;

public sealed class AmostraMicrobiaPageViewModel
{
    public IReadOnlyList<AmostraMicrobiaItemViewModel> Amostras { get; set; } =
        Array.Empty<AmostraMicrobiaItemViewModel>();

    public string Pesquisa { get; set; } = string.Empty;
    public string StatusFiltro { get; set; } = string.Empty;
    public string TipoFiltro { get; set; } = string.Empty;
    public IReadOnlyList<string> TiposDisponiveis { get; set; } = Array.Empty<string>();
    public string DataInicial { get; set; } = string.Empty;
    public string DataFinal { get; set; } = string.Empty;
    public string? ErroFiltro { get; set; }
    public bool MostrarDispensadas { get; set; }
    public string? Mensagem { get; set; }
    public int TotalPendentes => Amostras.Count(item =>
        item.Status is "Pendente" or "Separada" or "Enviada");
    public int TotalLaudosRecebidos => Amostras.Count(item =>
        item.Status is "Laudo recebido" or "Encerrada");
}

public sealed class AmostraMicrobiaItemViewModel
{
    public long IdOrdem { get; set; }
    public string Lote { get; set; } = string.Empty;
    public string StatusOrdem { get; set; } = string.Empty;
    public DateTime? DataCriacao { get; set; }
    public string Produto { get; set; } = string.Empty;
    public string Status { get; set; } = "Pendente";
    public DateOnly? DataEnvio { get; set; }
    public DateOnly? DataPrevistaLaudo { get; set; }
    public string ProtocoloLaboratorio { get; set; } = string.Empty;
    public string Resultado { get; set; } = string.Empty;
    public string Observacoes { get; set; } = string.Empty;
    public bool TemLaudo { get; set; }
    public bool AcompanhamentoSalvo { get; set; }
}

public sealed class AtualizarAmostraMicrobiaViewModel
{
    [Range(1, long.MaxValue)]
    public long IdOrdem { get; set; }

    [Required]
    [StringLength(30)]
    public string Status { get; set; } = "Pendente";

    public DateOnly? DataEnvio { get; set; }

    public DateOnly? DataPrevistaLaudo { get; set; }

    [StringLength(100)]
    public string? ProtocoloLaboratorio { get; set; }

    [StringLength(2000)]
    public string? Resultado { get; set; }

    [StringLength(1000)]
    public string? Observacoes { get; set; }

    public IFormFile? Laudo { get; set; }
}

public sealed class AmostrasLoginViewModel
{
    [Required]
    [StringLength(200)]
    public string Pin { get; set; } = string.Empty;
}
