using Estoque.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rotativa.AspNetCore;
using Rotativa.AspNetCore.Options;

namespace Estoque.Controllers;

public sealed partial class OperacoesController
{
    [HttpGet]
    public async Task<IActionResult> TermoTransferencia(int id, CancellationToken ct)
    {
        var termo = await CarregarTermoTransferencia(id, ct);
        return termo == null ? NotFound() : View(termo);
    }

    [HttpGet, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> PdfTermoTransferencia(int id, CancellationToken ct)
    {
        var termo = await CarregarTermoTransferencia(id, ct);
        if (termo == null) return NotFound();

        return new ViewAsPdf("TermoTransferenciaPdf", termo)
        {
            FileName = $"termo-transferencia-{id}.pdf",
            PageSize = Size.A4,
            PageMargins = new Margins(16, 16, 16, 16),
            CustomSwitches = "--disable-javascript --encoding UTF-8"
        };
    }

    private async Task<TermoTransferenciaDados?> CarregarTermoTransferencia(int id, CancellationToken ct)
    {
        var transferencia = await banco.TransferenciasPatrimonio.AsNoTracking()
            .SingleOrDefaultAsync(t => t.Id == id && t.Estado != EstadoTransferencia.Cancelada, ct);
        if (transferencia == null) return null;

        var equipamento = await banco.Movimentacoes.AsNoTracking()
            .Where(m => m.Id == transferencia.MovimentoReferenciaId)
            .Select(m => m.Produto!.Nome).SingleOrDefaultAsync(ct);
        equipamento ??= await ModeloConhecido(transferencia.Patrimonio, ct);
        return new TermoTransferenciaDados(transferencia, equipamento);
    }
}
