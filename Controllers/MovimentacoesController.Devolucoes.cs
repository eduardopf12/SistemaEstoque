using System.Data;
using System.Data.Common;
using Estoque.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EstoqueWeb.Controllers;

public partial class MovimentacoesController
{
    [HttpGet, Authorize(Policy = PermissoesEstoque.Movimentar)]
    public async Task<IActionResult> DevolverEquipamentos(int? saidaId, int? loteId, CancellationToken ct)
    {
        var saidas = await ConsultarSaidasParaDevolucao(saidaId, loteId, ct);
        if (saidas.Count == 0) return NotFound();
        return View(new PainelDevolucao(saidaId, loteId, "GTIC", await ClassificarDevolucoes(saidas, ct)));
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = PermissoesEstoque.Movimentar)]
    public async Task<IActionResult> DevolverEquipamentos(int? saidaId, int? loteId, int[]? selecionados,
        string? setorRecebimento, CancellationToken ct)
    {
        var setor = setorRecebimento?.Trim() ?? "";
        var ids = selecionados ?? [];
        if (!ModelState.IsValid || ids.Length is < 1 or > 50 || ids.Distinct().Count() != ids.Length ||
            setor.Length is < 1 or > 120)
            return VoltarDevolucao(saidaId, loteId, "Selecione de 1 a 50 equipamentos diferentes e informe o setor de recebimento.");

        try
        {
            await using var transacao = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var saidas = (await ConsultarSaidasParaDevolucao(saidaId, loteId, ct)).Where(m => ids.Contains(m.Id)).ToArray();
            if (saidas.Length != ids.Length)
                return VoltarDevolucao(saidaId, loteId, "A seleção contém itens que não pertencem à saída original.");

            var revisao = await ClassificarDevolucoes(saidas, ct);
            var impedido = revisao.FirstOrDefault(i => !i.PodeDevolver);
            if (impedido != null)
                return VoltarDevolucao(saidaId, loteId, $"Patrimônio {impedido.Patrimonio}: {impedido.Impedimento ?? "já devolvido"}. Confira a lista.");

            var produtoIds = saidas.Select(m => m.ProdutoId).Distinct().ToArray();
            var produtos = await _context.Produtos.Where(p => produtoIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
            if (produtos.Count != produtoIds.Length)
                return VoltarDevolucao(saidaId, loteId, "Um dos produtos da saída não está disponível.");

            foreach (var grupo in saidas.GroupBy(m => m.ProdutoId))
            {
                var produto = produtos[grupo.Key];
                var saldo = (long)produto.Estoque + grupo.Count();
                if (saldo is < 0 or > int.MaxValue)
                    return VoltarDevolucao(saidaId, loteId, $"O saldo de {produto.Nome} ficaria fora do limite.");
                produto.Quantidade = produto.Estoque = (int)saldo;
            }

            var agora = DateTime.Now;
            var lote = new LoteMovimentacao { Data = agora, Responsavel = OperadorAtual };
            foreach (var saida in saidas)
            {
                var codigo = saida.Patrimonio.Trim().ToUpperInvariant();
                lote.Movimentacoes.Add(new Movimentacao
                {
                    SaidaOriginalId = saida.Id, ProdutoId = saida.ProdutoId, Patrimonio = codigo,
                    Tipo = "Entrada", Quantidade = 1, Unidade = "UN", Setor = setor, Data = agora
                });
                var auditoria = CriarAuditoria("CREATE", produtos[saida.ProdutoId].Nome, 1, "Entrada", codigo);
                auditoria.Motivo = $"Devolução vinculada à saída #{saida.Id}. Origem registrada: {saida.Setor}. Recebimento: {setor}.";
                _context.Auditorias.Add(auditoria);
            }

            _context.LotesMovimentacao.Add(lote);
            await _context.SaveChangesAsync(ct);
            await transacao.CommitAsync(ct);
            TempData["MovimentacaoSucesso"] = $"{saidas.Length} equipamento(s) devolvido(s).";
            return RedirectToAction(nameof(DevolverEquipamentos), new { saidaId, loteId });
        }
        catch (Exception ex) when (ex is DbUpdateException or DbException)
        {
            return VoltarDevolucao(saidaId, loteId, "A devolução não foi concluída. Atualize a lista e confira os saldos antes de tentar novamente.");
        }
    }

    private Task<List<Movimentacao>> ConsultarSaidasParaDevolucao(int? saidaId, int? loteId, CancellationToken ct)
    {
        if (saidaId.HasValue == loteId.HasValue) return Task.FromResult(new List<Movimentacao>());
        return _context.Movimentacoes.AsNoTracking().Include(m => m.Produto)
            .Where(m => (loteId.HasValue ? m.LoteMovimentacaoId == loteId : m.Id == saidaId) &&
                (m.Tipo.Trim().ToUpper() == "SAIDA" || m.Tipo.Trim().ToUpper() == "SAÍDA"))
            .OrderBy(m => m.Id).ToListAsync(ct);
    }

    private async Task<IReadOnlyList<ItemDevolucao>> ClassificarDevolucoes(IReadOnlyList<Movimentacao> saidas, CancellationToken ct)
    {
        var ids = saidas.Select(m => m.Id).ToArray();
        var devolucoes = await _context.Movimentacoes.AsNoTracking()
            .Where(m => m.SaidaOriginalId.HasValue && ids.Contains(m.SaidaOriginalId.Value))
            .ToDictionaryAsync(m => m.SaidaOriginalId!.Value, m => m.Id, ct);
        var estornos = await _context.EstornosMovimentacao.AsNoTracking()
            .Where(e => ids.Contains(e.MovimentacaoOriginalId) || ids.Contains(e.MovimentacaoCompensatoriaId))
            .Select(e => new { e.MovimentacaoOriginalId, e.MovimentacaoCompensatoriaId }).ToListAsync(ct);
        var estornados = estornos.SelectMany(e => new[] { e.MovimentacaoOriginalId, e.MovimentacaoCompensatoriaId }).ToHashSet();

        var itens = new List<ItemDevolucao>(saidas.Count);
        foreach (var saida in saidas)
        {
            var codigo = saida.Patrimonio?.Trim().ToUpperInvariant() ?? "";
            int? devolucaoId = devolucoes.TryGetValue(saida.Id, out var retornoId) ? retornoId : null;
            string? impedimento = null;
            if (devolucaoId == null)
            {
                if (codigo.Length is < 1 or > 120 || saida.Quantidade != 1 || saida.Produto == null)
                    impedimento = "O item precisa ter produto, patrimônio e quantidade igual a 1.";
                else if (estornados.Contains(saida.Id))
                    impedimento = "Saída vinculada a um estorno.";
                else if (await MovimentosComPatrimonio(codigo).AnyAsync(m =>
                    m.Data > saida.Data || (m.Data == saida.Data && m.Id > saida.Id), ct))
                    impedimento = "O patrimônio já tem uma movimentação posterior.";
                else if (await _context.LocaisPatrimonio.AnyAsync(l =>
                    l.Patrimonio == codigo && l.TransferenciaPendenteId.HasValue, ct))
                    impedimento = "Transferência pendente de recebimento.";
            }
            itens.Add(new ItemDevolucao(saida.Id, codigo, saida.Produto?.Nome ?? "Produto indisponível", saida.Setor,
                devolucaoId, impedimento));
        }
        return itens;
    }

    private Task<bool> TemDevolucaoVinculada(Movimentacao mov, CancellationToken ct) =>
        mov.SaidaOriginalId.HasValue
            ? Task.FromResult(true)
            : _context.Movimentacoes.AnyAsync(m => m.SaidaOriginalId == mov.Id, ct);

    private IActionResult VoltarDevolucao(int? saidaId, int? loteId, string erro)
    {
        TempData["MovimentacaoErro"] = erro;
        return RedirectToAction(nameof(DevolverEquipamentos), new { saidaId, loteId });
    }
}
