using Estoque.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Estoque.Controllers;

public sealed partial class OperacoesController
{
    [HttpGet]
    public async Task<IActionResult> Pendencias([FromServices] IConfiguration configuracao, CancellationToken ct)
    {
        var prazo = PrazoRecebimento(configuracao);
        var limite = DateTime.Now.AddHours(-prazo);
        var envios = EnviosPendentes();
        var revisoes = InventariosEmRevisao();
        var reposicoes = banco.Produtos.AsNoTracking().Where(p => p.Estoque <= p.EstoqueMinimo);
        var totalEnvios = await envios.CountAsync(ct);
        var totalRevisoes = await revisoes.CountAsync(ct);
        var atrasados = await envios.CountAsync(t => t.SolicitadaEm <= limite, ct);
        var avisos = new ResumoNotificacoesPendencias(
            PermissoesEstoque.Pode(User, PermissoesEstoque.Aprovar) ? totalRevisoes : 0,
            PermissoesEstoque.Pode(User, PermissoesEstoque.Receber) ? atrasados : 0, await ContarGarantiasAtrasadas(configuracao, ct));

        var garantias = banco.ChamadosGarantia.AsNoTracking().Where(c => c.SolucionadoEm == null);
        ViewBag.TotalGarantiasAbertas = await garantias.CountAsync(ct);
        ViewBag.GarantiasAbertas = await garantias.OrderBy(c => c.DataAbertura).ThenBy(c => c.Id).Take(8).ToListAsync(ct);
        if (PermissoesEstoque.Pode(User, PermissoesEstoque.Movimentar))
        {
            var devolucoes = EstoqueWeb.Controllers.MovimentacoesController.ConsultarDevolucoesPendentes(banco);
            ViewBag.TotalDevolucoes = await devolucoes.CountAsync(ct);
            ViewBag.Devolucoes = await devolucoes.Include(m => m.Produto).OrderBy(m => m.Data).ThenBy(m => m.Id).Take(8).ToListAsync(ct);
        }

        return View(new PendenciasEstoque(
            totalEnvios, totalRevisoes, await reposicoes.CountAsync(ct), atrasados, prazo, limite, avisos,
            await envios.OrderBy(t => t.SolicitadaEm).ThenBy(t => t.Id).Take(8).ToListAsync(ct),
            await revisoes.OrderBy(c => c.AbertaEm).ThenBy(c => c.Id).Take(8).ToListAsync(ct),
            await reposicoes.OrderByDescending(p => (long)p.EstoqueMinimo - p.Estoque).ThenBy(p => p.Nome).Take(8).ToListAsync(ct), PrazoGarantia(configuracao)));
    }

    [HttpGet, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> ResumoNotificacoes([FromServices] IConfiguration configuracao, CancellationToken ct)
    {
        var aprovacoes = PermissoesEstoque.Pode(User, PermissoesEstoque.Aprovar)
            ? await InventariosEmRevisao().CountAsync(ct) : 0;
        var limite = DateTime.Now.AddHours(-PrazoRecebimento(configuracao));
        var atrasados = PermissoesEstoque.Pode(User, PermissoesEstoque.Receber)
            ? await EnviosPendentes().CountAsync(t => t.SolicitadaEm <= limite, ct) : 0;

        return Json(new ResumoNotificacoesPendencias(aprovacoes, atrasados, await ContarGarantiasAtrasadas(configuracao, ct)));
    }

    private Task<int> ContarGarantiasAtrasadas(IConfiguration configuracao, CancellationToken ct)
    {
        if (!PermissoesEstoque.Pode(User, PermissoesEstoque.Movimentar)) return Task.FromResult(0);
        var limite = LimiteGarantia(configuracao);
        return banco.ChamadosGarantia.CountAsync(c => c.SolucionadoEm == null && c.DataAbertura <= limite, ct);
    }

    private static DateOnly LimiteGarantia(IConfiguration configuracao) =>
        DateOnly.FromDateTime(DateTime.Today).AddDays(-PrazoGarantia(configuracao));

    private static int PrazoGarantia(IConfiguration configuracao) =>
        Math.Clamp(configuracao.GetValue<int?>("Pendencias:PrazoGarantiaDias") ?? 7, 1, 365);

    private static int PrazoRecebimento(IConfiguration configuracao) =>
        Math.Clamp(configuracao.GetValue<int?>("Pendencias:PrazoRecebimentoHoras") ?? 48, 1, 720);

    private IQueryable<TransferenciaPatrimonio> EnviosPendentes() =>
        banco.TransferenciasPatrimonio.AsNoTracking().Where(t => t.Estado == EstadoTransferencia.Pendente);

    private IQueryable<ConferenciaInventario> InventariosEmRevisao() =>
        banco.ConferenciasInventario.AsNoTracking().Where(c => c.Estado == EstadoConferencia.Revisao);
}
