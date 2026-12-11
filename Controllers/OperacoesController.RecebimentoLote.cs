using System.Data;
using System.Data.Common;
using Estoque.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Estoque.Controllers;

public sealed partial class OperacoesController
{
    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = PermissoesEstoque.Receber)]
    public async Task<IActionResult> ReceberTransferenciasEmLote(int[] ids, CancellationToken ct)
    {
        var selecionados = ids.Distinct().ToArray();
        if (!ModelState.IsValid || selecionados.Length is < 1 or > 50)
            return VoltarTransferencia("", "Selecione de 1 a 50 envios pendentes da mesma unidade de destino.");

        try
        {
            await using var transacao = await banco.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var envios = await banco.TransferenciasPatrimonio.Where(t => selecionados.Contains(t.Id))
                .OrderBy(t => t.Patrimonio).ToListAsync(ct);
            if (envios.Count != selecionados.Length || envios.Any(t => t.Estado != EstadoTransferencia.Pendente))
                return VoltarTransferencia("", "Um dos envios já foi encerrado. Atualize a seleção.");
            var destino = envios[0].Destino;
            if (envios.Any(t => !string.Equals(t.Destino, destino, StringComparison.OrdinalIgnoreCase)))
                return VoltarTransferencia("", "Selecione apenas envios para o mesmo destino.");

            var agora = DateTime.Now;
            foreach (var envio in envios)
            {
                var situacao = await ConsultarLocal(envio.Patrimonio, ct);
                if (situacao.Local is not { } local || local.TransferenciaPendenteId != envio.Id ||
                    situacao.MovimentoId != envio.MovimentoReferenciaId)
                    return VoltarTransferencia("", $"Revise a transferência do patrimônio {envio.Patrimonio}. Nenhum envio do lote foi recebido.");
                local.Setor = envio.Destino;
                local.TransferenciaPendenteId = null;
                local.Versao++;
                envio.Estado = EstadoTransferencia.Recebida;
                envio.EncerradaPor = Responsavel;
                envio.EncerradaEm = agora;
            }
            await banco.SaveChangesAsync(ct);
            await transacao.CommitAsync(ct);
            return VoltarTransferencia("", $"{envios.Count} transferência(s) recebida(s) em {destino}.");
        }
        catch (Exception ex) when (ex is DbUpdateException or DbException)
        {
            return VoltarTransferencia("", "Os envios mudaram durante a confirmação. Confira a seleção e tente novamente.");
        }
    }
}
