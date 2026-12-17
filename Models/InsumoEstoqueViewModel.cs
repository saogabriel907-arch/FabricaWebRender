namespace FabricaWebRender.Models
{
    public class InsumoEstoqueViewModel
    {
        public long id_insumo { get; set; }
        public string nome { get; set; } = "";
        public string categoria { get; set; } = string.Empty;
        public decimal quantidade { get; set; }
        public string unidade_medida { get; set; } = "KG";
        public string marca { get; set; } = "";
        public string lote_fabricante { get; set; } = "";
        public DateTimeOffset? atualizado_em { get; set; }
        public bool ativo { get; set; } = true;
    }
}