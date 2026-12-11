namespace Estoque.Models;

public sealed record VinculoPatrimonioDuplicado(string Codigo, int ProdutoId, string Produto,
    int QuantidadeMovimentacoes, int? MovimentacaoId);

public sealed record PossivelPatrimonioDuplicado(string Referencia,
    IReadOnlyList<VinculoPatrimonioDuplicado> Vinculos, bool ProdutosDiferentes);

public sealed record PatrimoniosDuplicadosDados(string Busca, bool SomenteProdutosDiferentes, int Total,
    int Pagina, int Paginas, IReadOnlyList<PossivelPatrimonioDuplicado> Itens);
