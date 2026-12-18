namespace FabricaWebRender.Models;

public sealed class GerenciadorPageViewModel
{
    public IReadOnlyList<GerenciadorInsumoViewModel> Insumos { get; init; } = Array.Empty<GerenciadorInsumoViewModel>();
    public IReadOnlyList<GerenciadorOrdemViewModel> OrdensAbertas { get; init; } = Array.Empty<GerenciadorOrdemViewModel>();
    public IReadOnlyList<GerenciadorOrdemViewModel> Ordens { get; init; } = Array.Empty<GerenciadorOrdemViewModel>();
    public IReadOnlyList<GerenciadorInsumoViewModel> ProdutosAcabados { get; init; } = Array.Empty<GerenciadorInsumoViewModel>();
    public IReadOnlyList<GerenciadorOperarioViewModel> Operarios { get; init; } = Array.Empty<GerenciadorOperarioViewModel>();
    public IReadOnlyList<GerenciadorMovimentacaoViewModel> BaixasRecentes { get; init; } = Array.Empty<GerenciadorMovimentacaoViewModel>();
    public IReadOnlyList<GerenciadorHistoricoEntradaViewModel> HistoricoEntradas { get; init; } = Array.Empty<GerenciadorHistoricoEntradaViewModel>();
    public IReadOnlyList<GerenciadorReagenteLaboratorioViewModel> ReagentesLaboratorio { get; init; } =
        Array.Empty<GerenciadorReagenteLaboratorioViewModel>();
    public IReadOnlyList<GerenciadorConsultaLoteViewModel> ResultadoConsultaLote { get; init; } = Array.Empty<GerenciadorConsultaLoteViewModel>();
    public string ConsultaLote { get; init; } = string.Empty;
    public bool PodeEscrever { get; init; }
    public bool PodeRegistrarBaixa { get; init; }
    public Guid NovaSolicitacaoBaixaId { get; init; } = Guid.NewGuid();
    public IReadOnlyList<GerenciadorSolicitacaoOperacaoViewModel> SolicitacoesOperacoes { get; init; } =
        Array.Empty<GerenciadorSolicitacaoOperacaoViewModel>();
    public IReadOnlyList<GerenciadorSolicitacaoBaixaViewModel> SolicitacoesBaixa { get; init; } =
        Array.Empty<GerenciadorSolicitacaoBaixaViewModel>();
    public string? Mensagem { get; init; }
    public string? Erro { get; init; }
}

public sealed class GerenciadorInsumoViewModel
{
    public long Id { get; init; }
    public string Nome { get; init; } = string.Empty;
    public string Categoria { get; init; } = string.Empty;
    public decimal Quantidade { get; init; }
    public string Unidade { get; init; } = string.Empty;
    public decimal EstoqueMinimo { get; init; }
    public bool Ativo { get; init; }
}

public sealed class GerenciadorInsumoFormViewModel
{
    public Guid SolicitacaoId { get; set; }
    public long? Id { get; set; }
    public string Nome { get; set; } = string.Empty;
    public string Categoria { get; set; } = string.Empty;
    public decimal Quantidade { get; set; }
    public string UnidadeMedida { get; set; } = string.Empty;
    public decimal EstoqueMinimo { get; set; }
    public bool Ativo { get; set; } = true;
}

public sealed class GerenciadorOrdemViewModel
{
    public long Id { get; init; }
    public string Lote { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public DateTime? DataCriacao { get; init; }
    public IReadOnlyList<GerenciadorProdutoOrdemViewModel> Produtos { get; init; } = Array.Empty<GerenciadorProdutoOrdemViewModel>();
}

public sealed class GerenciadorProdutoOrdemViewModel
{
    public long Id { get; init; }
    public string Nome { get; init; } = string.Empty;
    public decimal QuantidadeFardos { get; init; }
}

public sealed class GerenciadorOrdemFormViewModel
{
    public Guid SolicitacaoId { get; set; }
    public string Lote { get; set; } = string.Empty;
    public long? ProdutoId { get; set; }
    public decimal QuantidadeFardos { get; set; } = 1;
}

public sealed class GerenciadorOrdemEdicaoViewModel
{
    public Guid SolicitacaoId { get; set; }
    public long OrdemId { get; set; }
    public string Lote { get; set; } = string.Empty;
    public DateTime? DataCriacao { get; set; }
}

public sealed class GerenciadorItemOrdemFormViewModel
{
    public Guid SolicitacaoId { get; set; }
    public long OrdemId { get; set; }
    public long ProdutoId { get; set; }
    public decimal QuantidadeFardos { get; set; }
    public bool Remover { get; set; }
}

public sealed class GerenciadorConsultaLoteViewModel
{
    public long? IdOrdem { get; init; }
    public string LoteOrdem { get; init; } = string.Empty;
    public string StatusOrdem { get; init; } = string.Empty;
    public string Categoria { get; init; } = string.Empty;
    public string Insumo { get; init; } = string.Empty;
    public string LoteBobina { get; init; } = string.Empty;
    public decimal Quantidade { get; init; }
    public string Unidade { get; init; } = string.Empty;
    public string Operario { get; init; } = string.Empty;
}

public sealed class GerenciadorHistoricoEntradaViewModel
{
    public long Id { get; init; }
    public long? InsumoId { get; init; }
    public string Insumo { get; init; } = string.Empty;
    public string Tipo { get; init; } = string.Empty;
    public DateTime? DataHora { get; init; }
    public decimal Peso { get; init; }
    public string Fornecedor { get; init; } = string.Empty;
    public string Lote { get; init; } = string.Empty;
    public string NotaFiscal { get; init; } = string.Empty;
    public string Sif { get; init; } = string.Empty;
    public string DataFabricacao { get; init; } = string.Empty;
    public string DataValidade { get; init; } = string.Empty;
    public string Detalhes { get; init; } = string.Empty;
}

public sealed class GerenciadorHistoricoMateriaPrimaFormViewModel
{
    public Guid SolicitacaoId { get; set; }
    public long HistoricoId { get; set; }
    public long? InsumoId { get; set; }
    public string NomeInsumo { get; set; } = string.Empty;
    public DateTime? DataEntrada { get; set; }
    public decimal Quantidade { get; set; }
    public string Tipo { get; set; } = string.Empty;
    public string Fornecedor { get; set; } = string.Empty;
    public string Lote { get; set; } = string.Empty;
    public string DataFabricacao { get; set; } = string.Empty;
    public string DataValidade { get; set; } = string.Empty;
    public string NotaFiscal { get; set; } = string.Empty;
    public string Sif { get; set; } = string.Empty;
}

public sealed class GerenciadorReagenteLaboratorioViewModel
{
    public long Id { get; init; }
    public string Nome { get; init; } = string.Empty;
    public string Categoria { get; init; } = string.Empty;
    public string Lote { get; init; } = string.Empty;
    public DateTime? DataFabricacao { get; init; }
    public DateTime? DataValidade { get; init; }
    public DateTime? DataAbertura { get; init; }
    public decimal Quantidade { get; init; }
    public string UnidadeMedida { get; init; } = string.Empty;
    public decimal EstoqueMinimo { get; init; }
    public bool Ativo { get; init; }
}

public sealed class GerenciadorReagenteLaboratorioFormViewModel
{
    public Guid SolicitacaoId { get; set; }
    public long? Id { get; set; }
    public string Nome { get; set; } = string.Empty;
    public string Categoria { get; set; } = "Laboratório";
    public string Lote { get; set; } = string.Empty;
    public DateTime? DataFabricacao { get; set; }
    public DateTime? DataValidade { get; set; }
    public DateTime? DataAbertura { get; set; }
    public decimal Quantidade { get; set; }
    public string UnidadeMedida { get; set; } = "L";
    public decimal EstoqueMinimo { get; set; }
    public bool Ativo { get; set; } = true;
}

public sealed class GerenciadorConsumoMensalPageViewModel
{
    public int Mes { get; init; }
    public int Ano { get; init; }
    public string Categoria { get; init; } = "Todos";
    public long TotalMovimentacoes { get; init; }
    public IReadOnlyList<GerenciadorConsumoMensalViewModel> Itens { get; init; } =
        Array.Empty<GerenciadorConsumoMensalViewModel>();
    public string? Erro { get; init; }
}

public sealed class GerenciadorConsumoMensalViewModel
{
    public string Insumo { get; init; } = string.Empty;
    public string Categoria { get; init; } = string.Empty;
    public decimal Quantidade { get; init; }
    public string Unidade { get; init; } = string.Empty;
    public long Movimentacoes { get; init; }
}

public sealed class GerenciadorRelatorioProducaoPageViewModel
{
    public int Mes { get; init; }
    public int Ano { get; init; }
}

public sealed class GerenciadorSimuladorPageViewModel
{
    public string Modo { get; init; } = string.Empty;
    public IReadOnlyList<GerenciadorSimuladorResultadoViewModel> Itens { get; init; } =
        Array.Empty<GerenciadorSimuladorResultadoViewModel>();
}

public sealed class GerenciadorSimuladorResultadoViewModel
{
    public string Insumo { get; init; } = string.Empty;
    public string Unidade { get; init; } = string.Empty;
    public string GramaturaIdentificada { get; init; } = string.Empty;
    public decimal? ConsumoPorFardoKg { get; init; }
    public decimal EstoqueAtual { get; init; }
    public decimal? TotalFardosPossiveis { get; init; }
    public decimal? TotalMateriaPrimaKg { get; init; }
    public decimal? MediaConsumoPorKgMateriaPrima { get; init; }
    public decimal? MateriaPrimaPossivelKg { get; init; }
}

public sealed class GerenciadorRelatorioProducaoViewModel
{
    public IReadOnlyList<GerenciadorConsumoPorOrdemViewModel> ResumoConsumo { get; init; } =
        Array.Empty<GerenciadorConsumoPorOrdemViewModel>();
    public IReadOnlyList<GerenciadorBaixaDetalhadaViewModel> BaixasDetalhadas { get; init; } =
        Array.Empty<GerenciadorBaixaDetalhadaViewModel>();
    public IReadOnlyList<GerenciadorProducaoPlanejadaViewModel> ProducaoPlanejada { get; init; } =
        Array.Empty<GerenciadorProducaoPlanejadaViewModel>();
}

public sealed class GerenciadorConsumoPorOrdemViewModel
{
    public string Ordem { get; init; } = string.Empty;
    public string LoteOrdem { get; init; } = string.Empty;
    public string StatusOrdem { get; init; } = string.Empty;
    public long? InsumoId { get; init; }
    public string Insumo { get; init; } = string.Empty;
    public string Categoria { get; init; } = string.Empty;
    public string Unidade { get; init; } = string.Empty;
    public decimal Quantidade { get; init; }
    public long QuantidadeBaixas { get; init; }
}

public sealed class GerenciadorBaixaDetalhadaViewModel
{
    public long IdMovimentacao { get; init; }
    public DateTime? DataMovimentacao { get; init; }
    public long? IdOrdem { get; init; }
    public string LoteOrdem { get; init; } = string.Empty;
    public string StatusOrdem { get; init; } = string.Empty;
    public string ProdutoAssociado { get; init; } = string.Empty;
    public long? InsumoId { get; init; }
    public string Insumo { get; init; } = string.Empty;
    public string Categoria { get; init; } = string.Empty;
    public decimal Quantidade { get; init; }
    public string Unidade { get; init; } = string.Empty;
    public string LoteEntradaOuBobina { get; init; } = string.Empty;
    public string Operario { get; init; } = string.Empty;
}

public sealed class GerenciadorProducaoPlanejadaViewModel
{
    public long IdOrdem { get; init; }
    public string Lote { get; init; } = string.Empty;
    public DateTime? DataCriacao { get; init; }
    public string Status { get; init; } = string.Empty;
    public string Produto { get; init; } = string.Empty;
    public decimal FardosPlanejados { get; init; }
}

public sealed class GerenciadorOperarioViewModel
{
    public long Id { get; init; }
    public long? IdSqlServer { get; init; }
    public string Nome { get; init; } = string.Empty;
    public string Cargo { get; init; } = string.Empty;
    public string Setor { get; init; } = string.Empty;
    public bool Ativo { get; init; }
}

public sealed class GerenciadorOperarioFormViewModel
{
    public Guid SolicitacaoId { get; set; }
    public long? Id { get; set; }
    public long? IdSqlServer { get; set; }
    public string NomeOriginal { get; set; } = string.Empty;
    public string Nome { get; set; } = string.Empty;
    public string Cargo { get; set; } = string.Empty;
    public string Setor { get; set; } = "Geral";
    public bool Ativo { get; set; } = true;
}

public sealed class GerenciadorMovimentacaoViewModel
{
    public long Id { get; init; }
    public long? IdOrdem { get; init; }
    public string LoteOrdem { get; init; } = string.Empty;
    public string Insumo { get; init; } = string.Empty;
    public string Categoria { get; init; } = string.Empty;
    public decimal Quantidade { get; init; }
    public string Unidade { get; init; } = string.Empty;
    public string Operario { get; init; } = string.Empty;
    public string LoteBobina { get; init; } = string.Empty;
    public DateTime? DataMovimentacao { get; init; }
}

public sealed class GerenciadorEntradaViewModel
{
    public Guid SolicitacaoId { get; set; }
    public long InsumoId { get; set; }
    public decimal Quantidade { get; set; }
    public string Observacao { get; set; } = string.Empty;
}

public sealed class GerenciadorMateriaPrimaViewModel
{
    public Guid SolicitacaoId { get; set; }
    public string Tipo { get; set; } = string.Empty;
    public string Marca { get; set; } = string.Empty;
    public string Fornecedor { get; set; } = string.Empty;
    public string Lote { get; set; } = string.Empty;
    public string Sif { get; set; } = string.Empty;
    public string NotaFiscal { get; set; } = string.Empty;
    public DateOnly? DataFabricacao { get; set; }
    public DateOnly? DataValidade { get; set; }
    public DateOnly? DataEntrada { get; set; }
    public decimal Quantidade { get; set; }
}

public sealed class GerenciadorBaixaViewModel
{
    public Guid SolicitacaoId { get; set; }
    public long OrdemId { get; set; }
    public string Tipo { get; set; } = string.Empty;
    public long InsumoId { get; set; }
    public long? ProdutoId { get; set; }
    public long OperarioId { get; set; }
    public decimal Quantidade { get; set; }
    public string LoteBobina { get; set; } = string.Empty;
}

public sealed class GerenciadorSolicitacaoOperacaoViewModel
{
    public Guid Id { get; init; }
    public string Operacao { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public string ResumoSolicitado { get; init; } = string.Empty;
    public string Resultado { get; init; } = string.Empty;
    public string Erro { get; init; } = string.Empty;
    public DateTimeOffset CriadaEm { get; init; }
}

public sealed class GerenciadorSolicitacaoBaixaViewModel
{
    public Guid Id { get; init; }
    public long OrdemId { get; init; }
    public string Tipo { get; init; } = string.Empty;
    public long InsumoId { get; init; }
    public string Operario { get; init; } = string.Empty;
    public decimal Quantidade { get; init; }
    public string Status { get; init; } = string.Empty;
    public long? IdMovimentacao { get; init; }
    public string Erro { get; init; } = string.Empty;
    public DateTimeOffset CriadaEm { get; init; }
}
