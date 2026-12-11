using System.Data;
using System.Data.Common;
using Estoque.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Estoque.Controllers;

public sealed partial class OperacoesController
{
    [HttpGet, Authorize(Policy = PermissoesEstoque.Enviar)]
    public IActionResult EnviarTransferenciaEmLote() => View(new EnvioTransferenciasLote());

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = PermissoesEstoque.Enviar)]
    public async Task<IActionResult> EnviarTransferenciaEmLote(EnvioTransferenciasLote formulario, CancellationToken ct, bool conferir = false)
    {
        var destino = formulario.Destino?.Trim();
        var origem = formulario.Origem?.Trim();
        var texto = formulario.Patrimonios ?? "";
        if (!ModelState.IsValid || string.IsNullOrEmpty(destino) || destino.Length > 120 || origem?.Length > 120 || texto.Length > 6100)
        {
            ModelState.AddModelError("", "Informe um destino válido e até 50 patrimônios.");
            return View(formulario);
        }

        var codigos = texto.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(NormalizarPatrimonio).Distinct(StringComparer.Ordinal).OrderBy(c => c, StringComparer.Ordinal).ToArray();
        if (codigos.Length is < 1 or > 50 || codigos.Contains(""))
        {
            ModelState.AddModelError("", "Informe de 1 a 50 patrimônios, um por linha, com até 120 caracteres cada.");
            return View(formulario);
        }

        if (conferir)
        {
            var previa = new List<(string Codigo, string? Origem, string? Erro)>();
            foreach (var codigo in codigos)
            {
                var situacao = await ConsultarLocal(codigo, ct);
                previa.Add((codigo, situacao.Setor, ImpedimentoEnvio(situacao.Setor, situacao.Local, destino, origem)));
            }
            ViewBag.ConferenciaEnvio = previa;
            return View(formulario);
        }

        var erro = await RegistrarEnvios(codigos, destino, ct, origem);
        if (erro != null)
        {
            ModelState.AddModelError("", erro + " Nenhum envio do lote foi registrado.");
            return View(formulario);
        }

        return VoltarTransferencia("", $"{codigos.Length} transferência(s) enviada(s) para {destino}. Aguardam recebimento.");
    }

    private static string? ImpedimentoEnvio(string? setor, LocalPatrimonio? local, string destino, string? origem) => setor switch
    {
        null or { Length: > 120 } => "sem setor de origem válido",
        _ when local?.TransferenciaPendenteId != null => "já tem um envio pendente",
        _ when !string.IsNullOrEmpty(origem) && !setor.Equals(origem, StringComparison.OrdinalIgnoreCase) => "está fora do setor de origem informado",
        _ when setor.Equals(destino, StringComparison.OrdinalIgnoreCase) => "já está no destino informado",
        _ => null
    };

    private async Task<string?> RegistrarEnvios(IReadOnlyList<string> codigos, string destino, CancellationToken ct, string? origem = null)
    {
        try
        {
            await using var transacao = await banco.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var registros = new List<(TransferenciaPatrimonio Envio, LocalPatrimonio? Local)>();
            var erros = new List<string>();
            var agora = DateTime.Now;
            foreach (var codigo in codigos)
            {
                var situacao = await ConsultarLocal(codigo, ct);
                var erro = ImpedimentoEnvio(situacao.Setor, situacao.Local, destino, origem);
                if (erro != null)
                {
                    erros.Add($"{codigo}: {erro}");
                    continue;
                }
                registros.Add((new TransferenciaPatrimonio
                {
                    Patrimonio = codigo, Origem = situacao.Setor!, Destino = destino,
                    MovimentoReferenciaId = situacao.MovimentoId, SolicitadaPor = Responsavel, SolicitadaEm = agora
                }, situacao.Local));
            }
            if (erros.Count > 0) return string.Join("; ", erros) + ".";

            banco.TransferenciasPatrimonio.AddRange(registros.Select(r => r.Envio));
            await banco.SaveChangesAsync(ct);
            foreach (var (envio, existente) in registros)
            {
                var local = existente ?? new LocalPatrimonio { Patrimonio = envio.Patrimonio };
                if (existente == null) banco.LocaisPatrimonio.Add(local);
                local.Setor = envio.Origem;
                local.MovimentoReferenciaId = envio.MovimentoReferenciaId;
                local.TransferenciaPendenteId = envio.Id;
                local.Versao++;
            }
            await banco.SaveChangesAsync(ct);
            await transacao.CommitAsync(ct);
            return null;
        }
        catch (Exception ex) when (ex is DbUpdateException or DbException)
        {
            return "O histórico mudou durante o envio. Confira os patrimônios e tente novamente.";
        }
    }
}
