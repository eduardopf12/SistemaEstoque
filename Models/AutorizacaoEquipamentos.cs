using System.ComponentModel.DataAnnotations;

namespace Estoque.Models;

public sealed class AutorizacaoEquipamentos
{
    public const string Governo = "GOVERNO DO ESTADO DO ESPIRITO SANTO";
    public const string Secretaria = "Secretaria de Estado da Justiça - SEJUS";
    [Required] public DateOnly? Solicitacao { get; set; }
    [Required, StringLength(75)] public string? Responsavel { get; set; }
    [Required, StringLength(45)] public string? Documento { get; set; }
    [Required, StringLength(50)] public string? Acesso { get; set; }
    [Required] public DateOnly? Movimento { get; set; }
    public DateOnly? Retorno { get; set; }
    [StringLength(75)] public string? Chefia { get; set; }
    public DateOnly? Autorizacao { get; set; }
    [Required, StringLength(55)] public string? Motivo { get; set; }
}
