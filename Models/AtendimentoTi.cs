using System.ComponentModel.DataAnnotations;

namespace Estoque.Models;

public sealed class EquipamentoTi
{
    [Key, MaxLength(120)] public string Patrimonio { get; set; } = "";
    [MaxLength(180)] public string Modelo { get; set; } = "";
    [MaxLength(500)] public string? ChamadoGlpi { get; set; }
    [MaxLength(120)] public string? NumeroSerie { get; set; }
    public DateOnly? GarantiaAte { get; set; }
    [MaxLength(180)] public string? ReferenciaGarantia { get; set; }
    [MaxLength(120)] public string? UnidadeDevolucao { get; set; }
    [MaxLength(120)] public string? SetorDevolucao { get; set; }
    public DateTime? DevolvidoEm { get; set; }
    public int? AtendimentoAbertoId { get; set; }
    [ConcurrencyCheck] public int Versao { get; set; }
}

public enum EtapaAtendimentoTi
{
    Triagem,
    Manutencao,
    Pronto
}

public sealed class AtendimentoTi
{
    public int Id { get; set; }
    public EtapaAtendimentoTi Etapa { get; set; }
    public int? TecnicoId { get; set; }
    [ConcurrencyCheck] public int Versao { get; set; }
    [MaxLength(120)] public string Patrimonio { get; set; } = "";
    [MaxLength(80)] public string Chamado { get; set; } = "";
    [MaxLength(80)] public string Tipo { get; set; } = "";
    [MaxLength(120)] public string UnidadeOrigem { get; set; } = "";
    [MaxLength(120)] public string SetorOrigem { get; set; } = "";
    [MaxLength(1000)] public string? Observacao { get; set; }
    [MaxLength(256)] public string RecebidoPor { get; set; } = "";
    public DateTime RecebidoEm { get; set; }
    [MaxLength(120)] public string? UnidadeDestino { get; set; }
    [MaxLength(120)] public string? SetorDestino { get; set; }
    [MaxLength(256)] public string? DevolvidoPor { get; set; }
    [MaxLength(1000)] public string? ServicoRealizado { get; set; }
    public DateTime? DevolvidoEm { get; set; }
}

public sealed record PatrimonioEmEstoque(string Codigo, DateTime Entrada);
