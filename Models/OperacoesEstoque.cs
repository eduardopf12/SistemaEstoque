using System.ComponentModel.DataAnnotations;

namespace Estoque.Models;

public enum EstadoConferencia { Contagem, Revisao, Aprovada, Cancelada }
public enum EstadoTransferencia { Pendente, Recebida, Cancelada }

public sealed class ConferenciaInventario
{
    public int Id { get; set; }
    [MaxLength(120)] public string Nome { get; set; } = "";
    [MaxLength(256)] public string AbertaPor { get; set; } = "";
    public DateTime AbertaEm { get; set; }
    public EstadoConferencia Estado { get; set; }
    [MaxLength(256)] public string? DecididaPor { get; set; }
    public DateTime? DecididaEm { get; set; }
    [MaxLength(500)] public string? Motivo { get; set; }
    [ConcurrencyCheck] public int Versao { get; set; }
    public List<ContagemInventario> Contagens { get; set; } = [];
}

public sealed class ContagemInventario
{
    public int Id { get; set; }
    public int ConferenciaInventarioId { get; set; }
    public int ProdutoId { get; set; }
    [MaxLength(255)] public string ProdutoNome { get; set; } = "";
    [MaxLength(120)] public string Setor { get; set; } = "";
    public int SaldoInicial { get; set; }
    public int Quantidade { get; set; }
    [MaxLength(256)] public string ContadoPor { get; set; } = "";
    public DateTime ContadoEm { get; set; }
}

public sealed class LocalPatrimonio
{
    [Key, MaxLength(120)] public string Patrimonio { get; set; } = "";
    [MaxLength(120)] public string Setor { get; set; } = "";
    public int MovimentoReferenciaId { get; set; }
    public int? TransferenciaPendenteId { get; set; }
    [ConcurrencyCheck] public int Versao { get; set; }
}

public sealed class TransferenciaPatrimonio
{
    public int Id { get; set; }
    [MaxLength(120)] public string Patrimonio { get; set; } = "";
    [MaxLength(120)] public string Origem { get; set; } = "";
    [MaxLength(120)] public string Destino { get; set; } = "";
    public int MovimentoReferenciaId { get; set; }
    public EstadoTransferencia Estado { get; set; }
    [MaxLength(256)] public string SolicitadaPor { get; set; } = "";
    public DateTime SolicitadaEm { get; set; }
    [MaxLength(256)] public string? EncerradaPor { get; set; }
    public DateTime? EncerradaEm { get; set; }
}

public sealed record ProdutoParaConferencia(int Id, string Nome, int Saldo);
public sealed record ConferenciaDetalhes(ConferenciaInventario Conferencia, IReadOnlyList<ProdutoParaConferencia> Produtos);
public sealed record TransferenciasPainel(string Patrimonio, string? SetorAtual, IReadOnlyList<TransferenciaPatrimonio> Registros);

public sealed record TermoTransferenciaDados(TransferenciaPatrimonio Transferencia, string? Equipamento);

public sealed class EnvioTransferenciasLote
{
    public string? Destino { get; set; }
    public string? Origem { get; set; }
    public string? Patrimonios { get; set; }
}
