namespace Estoque.Models;

public sealed record BuscaEstoqueViewModel(
    string Termo,
    IReadOnlyList<Produto> Produtos,
    Movimentacao? UltimaMovimentacao);
