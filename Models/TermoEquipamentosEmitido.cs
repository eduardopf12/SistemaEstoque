using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Estoque.Models;

[Index(nameof(EmitidoPor), nameof(EmitidoEm))]
public sealed class TermoEquipamentosEmitido
{
    public int Id { get; set; }
    public DateTime EmitidoEm { get; set; }
    [MaxLength(256)] public string EmitidoPor { get; set; } = "";
    [MaxLength(75)] public string Responsavel { get; set; } = "";
    [MaxLength(50)] public string Setor { get; set; } = "";
    [MaxLength(6100)] public string Patrimonios { get; set; } = "";
    [MaxLength(120)] public string NomeArquivo { get; set; } = "";
    public byte[] Documento { get; set; } = [];
}

public sealed record TermoEquipamentosHistoricoItem(int Id, DateTime EmitidoEm, string Responsavel,
    string Setor, string Patrimonios);
