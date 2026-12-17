namespace FabricaWebRender.Models
{
    public class EstoquePageViewModel
    {
        public IReadOnlyList<InsumoEstoqueViewModel> Registros { get; set; } = Array.Empty<InsumoEstoqueViewModel>();
        public string CategoriaSelecionada { get; set; } = "todas";
        public string OrdenacaoSelecionada { get; set; } = "quantidade_desc";
        public string PesquisaSelecionada { get; set; } = string.Empty;
        public string StatusSelecionado { get; set; } = "todos";
        public string DataInicial { get; set; } = string.Empty;
        public string DataFinal { get; set; } = string.Empty;
        public string? ErroFiltro { get; set; }
        public bool Imprimir { get; set; }
    }
}
