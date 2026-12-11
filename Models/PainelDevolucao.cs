namespace Estoque.Models;

public sealed record ItemDevolucao(
    int SaidaId, string Patrimonio, string Produto, string Setor,
    int? DevolucaoId, string? Impedimento)
{
    public bool PodeDevolver => DevolucaoId == null && Impedimento == null;
}

public sealed record PainelDevolucao(
    int? SaidaId, int? LoteId, string SetorRecebimento, IReadOnlyList<ItemDevolucao> Itens);
