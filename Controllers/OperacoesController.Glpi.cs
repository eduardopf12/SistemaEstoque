using Estoque.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Estoque.Controllers;

public sealed partial class OperacoesController
{
    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = PermissoesEstoque.Movimentar)]
    public async Task<IActionResult> VincularChamadoGlpi(string? patrimonio, string? chamado, CancellationToken ct)
    {
        var codigo = NormalizarPatrimonio(patrimonio);
        var modelo = codigo.Length == 0 ? null : await ModeloConhecido(codigo, ct);
        if (modelo == null) return NotFound();

        chamado = chamado?.Trim() ?? "";
        if (chamado.Length > 500 || (chamado.Length > 0 && !NumeroGlpi(chamado) && !UrlGlpiValida(chamado)))
        {
            TempData["Operacao"] = "Informe o número do chamado ou um link HTTP/HTTPS válido do GLPI.";
            return RedirectToAction(nameof(Patrimonio), null, new { patrimonio = codigo }, "chamado-glpi");
        }

        var equipamento = await banco.EquipamentosTi.FindAsync([codigo], ct);
        if (equipamento == null && chamado.Length > 0)
        {
            equipamento = new EquipamentoTi { Patrimonio = codigo, Modelo = modelo.Length > 180 ? modelo[..180] : modelo };
            banco.EquipamentosTi.Add(equipamento);
        }
        if (equipamento != null)
        {
            equipamento.ChamadoGlpi = chamado.Length == 0 ? null : chamado;
            equipamento.Versao++;
        }

        try
        {
            await banco.SaveChangesAsync(ct);
            TempData["Operacao"] = chamado.Length == 0 ? "Vínculo com o GLPI removido." : "Chamado do GLPI salvo na ficha.";
        }
        catch (DbUpdateException)
        {
            TempData["Operacao"] = "A ficha foi alterada em outro acesso. Confira o chamado e tente novamente.";
        }
        return RedirectToAction(nameof(Patrimonio), null, new { patrimonio = codigo }, "chamado-glpi");
    }

    private static string? LinkDoGlpi(string? chamado, IConfiguration configuracao)
    {
        if (chamado == null) return null;
        if (UrlGlpiValida(chamado)) return chamado;
        var raiz = configuracao["Glpi:UrlBase"]?.Trim();
        return NumeroGlpi(chamado) && raiz != null && UrlGlpiValida(raiz)
            ? raiz.TrimEnd('/') + "/front/ticket.form.php?id=" + chamado
            : null;
    }

    private static bool NumeroGlpi(string valor) => valor.Length is > 0 and <= 20 && valor.All(char.IsAsciiDigit);

    private static bool UrlGlpiValida(string valor) =>
        Uri.TryCreate(valor, UriKind.Absolute, out var url) && url.Scheme is "http" or "https" &&
        url.Host.Length > 0 && url.UserInfo.Length == 0 && !valor.Any(char.IsControl);
}
