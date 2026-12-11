namespace Estoque.Models;

public sealed record ProgressoOperacao(IReadOnlyList<string> Etapas, int Atual, string ProximaAcao, string? Encerrada = null);
