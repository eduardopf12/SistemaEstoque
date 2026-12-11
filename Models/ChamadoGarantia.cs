using System.ComponentModel.DataAnnotations;

namespace Estoque.Models;

public sealed class ChamadoGarantia
{
    public int Id { get; set; }
    [MaxLength(120)] public string Patrimonio { get; set; } = "";
    [MaxLength(180)] public string Equipamento { get; set; } = "";
    [MaxLength(100)] public string Ticket { get; set; } = "";
    public DateOnly DataAbertura { get; set; }
    public DateTime? SolucionadoEm { get; set; }
}

public sealed record ConsultaGarantias(string Busca, IReadOnlyList<ChamadoGarantia> Chamados, string? ModeloEncontrado, string Situacao, int Abertos, int Solucionados, int Pagina, int TotalPaginas, int Atrasados);
