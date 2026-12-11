using System.ComponentModel.DataAnnotations;

namespace Estoque.Models;

public sealed class RedefinirSenhaForm
{
    [Required, StringLength(2048)] public string Token { get; set; } = "";
    [Required, StringLength(72, MinimumLength = 12)] public string NovaSenha { get; set; } = "";
    [Required, Compare(nameof(NovaSenha), ErrorMessage = "As senhas não conferem.")]
    public string ConfirmarSenha { get; set; } = "";
}
