namespace Estoque.Models;

public sealed class CorrecaoProdutoLote
{
    public string? Patrimonios { get; set; }
    public int? ProdutoOrigemId { get; set; }
    public int NovoProdutoId { get; set; }
    public bool CorrigirHistorico { get; set; }
    public string? Motivo { get; set; }
}

public sealed record CorrecaoProdutoLoteItem(string Patrimonio, int? MovimentacaoId, string? Produto, string? Erro,
    IReadOnlyList<Movimentacao>? Historico = null);
