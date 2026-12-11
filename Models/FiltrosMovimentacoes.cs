using System.ComponentModel.DataAnnotations;

namespace Estoque.Models;

public sealed class FiltrosMovimentacoes : IValidatableObject
{
    [StringLength(100)]
    public string? Produto { get; set; }

    [RegularExpression("^(Entrada|Saida)$", ErrorMessage = "Selecione um tipo de movimentação válido.")]
    public string? Tipo { get; set; }

    [StringLength(100)]
    public string? Setor { get; set; }

    [StringLength(100)]
    public string? Patrimonio { get; set; }

    [DataType(DataType.Date)]
    public DateOnly? Inicio { get; set; }

    [DataType(DataType.Date)]
    public DateOnly? Fim { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Inicio.HasValue && Fim.HasValue && Inicio > Fim)
            yield return new ValidationResult("A data inicial deve ser anterior ou igual à final.");
    }
}
