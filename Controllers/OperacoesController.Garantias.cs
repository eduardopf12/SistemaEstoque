using Estoque.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Estoque.Controllers;

public sealed partial class OperacoesController
{
    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = PermissoesEstoque.Movimentar)]
    public async Task<IActionResult> RegistrarChamadoGarantia(string? patrimonio, string? ticket, DateOnly? dataAbertura,
        CancellationToken ct)
    {
        var codigo = NormalizarPatrimonio(patrimonio);
        var modelo = codigo.Length == 0 ? null : await ModeloConhecido(codigo, ct);
        if (modelo == null) return NotFound();

        ticket = ticket?.Trim();
        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(ticket) || ticket.Length > 100 ||
            dataAbertura == null || dataAbertura > DateOnly.FromDateTime(DateTime.Today))
        {
            TempData["GarantiaErro"] = "Informe o ticket e uma data de abertura válida, até hoje.";
            return RedirectToAction(nameof(Patrimonio), null, new { patrimonio = codigo }, "dados-ti");
        }

        if (await banco.ChamadosGarantia.AnyAsync(c => c.Patrimonio == codigo && c.Ticket == ticket, ct))
        {
            TempData["GarantiaErro"] = "Este ticket já está cadastrado para o patrimônio.";
            return RedirectToAction(nameof(Patrimonio), null, new { patrimonio = codigo }, "dados-ti");
        }

        banco.ChamadosGarantia.Add(new ChamadoGarantia
        {
            Patrimonio = codigo, Equipamento = modelo.Length > 180 ? modelo[..180] : modelo,
            Ticket = ticket, DataAbertura = dataAbertura.Value
        });
        try
        {
            await banco.SaveChangesAsync(ct);
            TempData["GarantiaSucesso"] = "Chamado de garantia registrado.";
        }
        catch (DbUpdateException)
        {
            TempData["GarantiaErro"] = "Não foi possível registrar o chamado. Confira se o ticket já existe.";
        }
        return RedirectToAction(nameof(Patrimonio), null, new { patrimonio = codigo }, "dados-ti");
    }

    [HttpGet]
    public async Task<IActionResult> Garantias(string? busca, string? situacao, [FromServices] IConfiguration configuracao, CancellationToken ct, int pagina = 1)
    {
        const int porPagina = 30;
        busca = busca?.Trim() ?? "";
        situacao = situacao is "solucionados" or "todos" or "atrasados" ? situacao : "abertos";
        if (busca.Length > 120)
        {
            ModelState.AddModelError(nameof(busca), "Use até 120 caracteres na busca.");
            return View(new ConsultaGarantias(busca, [], null, situacao, 0, 0, 1, 1, 0));
        }

        var chamados = banco.ChamadosGarantia.AsNoTracking();
        string? modelo = null;
        if (busca.Length > 0)
        {
            var termo = busca.ToUpperInvariant();
            chamados = chamados.Where(c => c.Patrimonio.Contains(termo) || c.Ticket.ToUpper().Contains(termo) ||
                c.Equipamento.ToUpper().Contains(termo));
            modelo = await ModeloConhecido(termo, ct);
        }
        var abertos = await chamados.CountAsync(c => c.SolucionadoEm == null, ct);
        var solucionados = await chamados.CountAsync(c => c.SolucionadoEm != null, ct);
        var limite = LimiteGarantia(configuracao);
        var vencidos = chamados.Where(c => c.SolucionadoEm == null && c.DataAbertura <= limite);
        var atrasados = await vencidos.CountAsync(ct);
        var total = situacao switch { "todos" => abertos + solucionados, "atrasados" => atrasados, "abertos" => abertos, _ => solucionados };
        var paginas = Math.Max(1, (int)Math.Ceiling(total / (double)porPagina));
        pagina = Math.Clamp(pagina, 1, paginas);
        var ordenados = situacao switch
        {
            "atrasados" => vencidos.OrderBy(c => c.DataAbertura).ThenBy(c => c.Id),
            "abertos" => chamados.Where(c => c.SolucionadoEm == null).OrderBy(c => c.DataAbertura).ThenBy(c => c.Id),
            "solucionados" => chamados.Where(c => c.SolucionadoEm != null).OrderByDescending(c => c.SolucionadoEm).ThenByDescending(c => c.Id),
            _ => chamados.OrderByDescending(c => c.DataAbertura).ThenByDescending(c => c.Id)
        };
        var lista = await ordenados.Skip((pagina - 1) * porPagina).Take(porPagina).ToListAsync(ct);
        return View(new ConsultaGarantias(busca, lista, modelo, situacao, abertos, solucionados, pagina, paginas, atrasados));
    }


    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = PermissoesEstoque.Movimentar)]
    public async Task<IActionResult> SolucionarChamadoGarantia(int id, string? busca, bool voltarParaLista, CancellationToken ct, string? situacao = null, int pagina = 1)
    {
        var chamado = await banco.ChamadosGarantia.AsNoTracking().Where(c => c.Id == id)
            .Select(c => new { c.Patrimonio }).SingleOrDefaultAsync(ct);
        if (chamado == null) return NotFound();

        var agora = DateTime.Now;
        var alterados = await banco.ChamadosGarantia.Where(c => c.Id == id && c.SolucionadoEm == null)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.SolucionadoEm, agora), ct);
        TempData["GarantiaSucesso"] = alterados > 0 ? "Chamado marcado como solucionado." : "Este chamado já está solucionado.";
        return voltarParaLista
            ? RedirectToAction(nameof(Garantias), new { busca, situacao, pagina })
            : RedirectToAction(nameof(Patrimonio), null, new { patrimonio = chamado.Patrimonio }, "dados-ti");
    }

    private async Task<string?> ModeloConhecido(string codigo, CancellationToken ct)
    {
        var tecnico = await banco.EquipamentosTi.AsNoTracking().Where(e => e.Patrimonio == codigo)
            .Select(e => e.Modelo).FirstOrDefaultAsync(ct);
        if (tecnico != null) return tecnico;
        var catalogo = await MovimentosDoPatrimonio(codigo).AsNoTracking()
            .OrderByDescending(m => m.Data).ThenByDescending(m => m.Id).Select(m => m.Produto!.Nome).FirstOrDefaultAsync(ct);
        return catalogo ?? await banco.Produtos.AsNoTracking().Where(p => p.Patrimonio != null && p.Patrimonio.Trim().ToUpper() == codigo)
            .OrderBy(p => p.Id).Select(p => p.Nome).FirstOrDefaultAsync(ct);
    }

}
