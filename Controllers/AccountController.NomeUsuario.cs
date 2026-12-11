using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Estoque.Controllers;

public partial class AccountController
{
    [HttpGet, Authorize]
    public async Task<IActionResult> MinhaConta(CancellationToken ct)
    {
        var email = User.FindFirstValue(ClaimTypes.Email);
        var conta = await _context.Usuarios.AsNoTracking().FirstOrDefaultAsync(u => u.Email == email, ct);
        if (conta == null) return NotFound();
        ViewBag.Email = conta.Email;
        return View(model: conta.NomeUsuario ?? "");
    }

    [HttpPost, Authorize, ValidateAntiForgeryToken]
    public async Task<IActionResult> MinhaConta(string? nomeUsuario, CancellationToken ct)
    {
        var email = User.FindFirstValue(ClaimTypes.Email);
        var conta = await _context.Usuarios.FirstOrDefaultAsync(u => u.Email == email, ct);
        if (conta == null) return NotFound();
        ViewBag.Email = conta.Email;

        var normalizado = ValidarNomeUsuario(nomeUsuario, conta.Id);
        if (!ModelState.IsValid) return View(model: nomeUsuario ?? "");

        conta.NomeUsuario = normalizado;
        if (!SalvarNomeUsuario()) return View(model: nomeUsuario ?? "");
        TempData["Sucesso"] = "Nome de usuário atualizado.";
        return RedirectToAction(nameof(MinhaConta));
    }

    private string? ValidarNomeUsuario(string? nome, int? id)
    {
        nome = nome?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(nome)) return null;
        if (!Regex.IsMatch(nome, @"\A[a-z0-9][a-z0-9._-]{2,39}\z", RegexOptions.CultureInvariant))
            ModelState.AddModelError("NomeUsuario", "Use de 3 a 40 caracteres, começando por uma letra ou número. Também são aceitos ponto, hífen e sublinhado.");
        else if (_context.Usuarios.Any(u => (id == null || u.Id != id) && (u.NomeUsuario == nome || u.Email == nome)))
            ModelState.AddModelError("NomeUsuario", "Este nome de usuário já está em uso.");
        return nome;
    }

    private bool SalvarNomeUsuario()
    {
        try
        {
            _context.SaveChanges();
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is MySqlConnector.MySqlException { Number: 1062 } erro &&
            erro.Message.Contains("IX_Usuarios_NomeUsuario", StringComparison.OrdinalIgnoreCase))
        {
            ModelState.AddModelError("NomeUsuario", "Este nome de usuário já está em uso.");
            return false;
        }
    }
}
