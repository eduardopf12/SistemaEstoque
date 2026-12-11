using Estoque.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rotativa.AspNetCore;
using Rotativa.AspNetCore.Options;

namespace Estoque.Controllers;

public sealed partial class OperacoesController
{
    [HttpGet]
    public async Task<IActionResult> HistoricoUnidade(string? unidade, DateOnly? desde, DateOnly? ate,
        [FromServices] ILogger<OperacoesController> logger, int pagina = 1, bool pdf = false, CancellationToken ct = default)
    {
        unidade = unidade?.Trim() ?? "";
        if (unidade.Length > 120 || desde > ate || !ModelState.IsValid)
            return BadRequest("Informe uma unidade e um período válidos.");
        ViewBag.Unidade = unidade;
        ViewBag.Desde = desde?.ToString("yyyy-MM-dd");
        ViewBag.Ate = ate?.ToString("yyyy-MM-dd");
        if (pdf && unidade.Length == 0) return BadRequest("Selecione uma unidade para exportar.");
        if (unidade.Length == 0)
            return View(new HistoricoUnidadeDados([], [], 1, 1, 0));

        var localizacoes = await ConsultarLocalizacoes(ct);
        var atuais = localizacoes.Values.Where(p => string.Equals(p.Setor, unidade, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(p.Unidade, unidade, StringComparison.OrdinalIgnoreCase)).OrderBy(p => p.Codigo).ToArray();

        var chave = unidade.ToUpperInvariant();
        var movimentos = banco.Movimentacoes.AsNoTracking()
            .Where(m => m.Setor.Trim().ToUpper() == chave);
        var transferencias = banco.TransferenciasPatrimonio.AsNoTracking()
            .Where(t => (t.Origem.Trim().ToUpper() == chave || t.Destino.Trim().ToUpper() == chave) &&
                t.Estado == EstadoTransferencia.Recebida && t.EncerradaEm.HasValue);
        if (desde is { } primeiroDia)
        {
            var inicio = primeiroDia.ToDateTime(TimeOnly.MinValue);
            movimentos = movimentos.Where(m => m.Data >= inicio);
            transferencias = transferencias.Where(t => t.EncerradaEm >= inicio);
        }
        if (ate is { } ultimoDia)
        {
            var fim = ultimoDia.ToDateTime(TimeOnly.MaxValue);
            movimentos = movimentos.Where(m => m.Data <= fim);
            transferencias = transferencias.Where(t => t.EncerradaEm <= fim);
        }

        var tamanho = pdf ? 2000 : 30;
        if (pdf) pagina = 1;
        var total = await movimentos.CountAsync(ct) + await transferencias.CountAsync(ct);
        if (pdf && total > tamanho) return BadRequest("O PDF aceita até 2.000 movimentações. Reduza o período e tente novamente.");
        var paginas = Math.Max(1, (int)Math.Ceiling(total / (double)tamanho));
        pagina = Math.Clamp(pagina, 1, paginas);
        var limite = (int)Math.Min((long)pagina * tamanho, total);
        var registros = await movimentos.OrderByDescending(m => m.Data).ThenByDescending(m => m.Id).Take(limite)
            .Select(m => new EventoUnidade(m.Id, m.Data, m.Tipo == "Saida" ? "Saída" : m.Tipo,
                m.Patrimonio, m.Produto!.Nome, m.Setor, false)).ToListAsync(ct);
        var recebimentos = await transferencias.OrderByDescending(t => t.EncerradaEm).ThenByDescending(t => t.Id)
            .Take(limite).Select(t => new EventoUnidade(t.Id, t.EncerradaEm!.Value,
                t.Destino.Trim().ToUpper() == chave ? "Transferência recebida" : "Transferência concluída",
                t.Patrimonio, null, t.Origem + " → " + t.Destino, true)).ToListAsync(ct);
        var eventos = registros.Concat(recebimentos).OrderByDescending(e => e.Data)
            .ThenByDescending(e => e.Transferencia).ThenByDescending(e => e.Id)
            .Skip((pagina - 1) * tamanho).Take(tamanho).ToArray();
        var dados = new HistoricoUnidadeDados(atuais, eventos, pagina, paginas, total);
        if (!pdf) return View(dados);

        var relatorio = new ViewAsPdf("HistoricoUnidadePdf", dados)
        {
            PageOrientation = Orientation.Landscape,
            CustomSwitches = "--disable-javascript"
        };
        relatorio.ViewData = new Microsoft.AspNetCore.Mvc.ViewFeatures.ViewDataDictionary(ViewData)
        {
            Model = dados
        };
        try
        {
            var arquivo = await relatorio.BuildFile(ControllerContext);
            if (arquivo is { Length: >= 5 } && arquivo.AsSpan(0, 5).SequenceEqual("%PDF-"u8))
                return File(arquivo, "application/pdf", "historico-unidade.pdf");
            logger.LogWarning("O conversor retornou um PDF inválido para o histórico por unidade.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Falha ao converter o histórico por unidade para PDF.");
        }
        ViewBag.ModoImpressao = true;
        return View("HistoricoUnidadePdf", dados);
    }
}
