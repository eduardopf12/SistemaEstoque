using System.Data;
using System.Security.Claims;
using Estoque.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EstoqueWeb.Controllers;

public partial class MovimentacoesController
{
    private string OperadorAtual => User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? "Sistema";

    [HttpGet, Authorize(Policy = PermissoesEstoque.Movimentar)]
    public async Task<IActionResult> Lote(CancellationToken ct)
    {
        await CarregarProdutosLote(ct);
        return View(new FormularioMovimentacaoLote());
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = PermissoesEstoque.Movimentar)]
    public async Task<IActionResult> Lote(FormularioMovimentacaoLote lote, CancellationToken ct, bool conferir = false)
    {
        if (lote.Tipo is not ("Entrada" or "Saida"))
            ModelState.AddModelError(nameof(lote.Tipo), "Selecione entrada ou saída.");
        var setor = lote.Setor?.Trim() ?? "";
        if (setor.Length is < 1 or > 120)
            ModelState.AddModelError(nameof(lote.Setor), "Informe um setor com até 120 caracteres.");
        if (lote.Itens.Count is < 1 or > 50)
            ModelState.AddModelError(nameof(lote.Itens), "O lote precisa ter entre 1 e 50 itens.");

        var codigos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in lote.Itens.Take(50))
        {
            item.Patrimonio = item.Patrimonio?.Trim().ToUpperInvariant();
            if (item.ProdutoId < 1)
                ModelState.AddModelError("", string.IsNullOrEmpty(item.Patrimonio)
                    ? "Há uma linha sem produto." : $"Patrimônio {item.Patrimonio} sem produto vinculado na lista.");
            if (item.Quantidade < 1)
                ModelState.AddModelError("", "Cada linha precisa de uma quantidade maior que zero.");
            if (!string.IsNullOrEmpty(item.Patrimonio) &&
                (item.Patrimonio.Length > 120 || item.Quantidade != 1 || !codigos.Add(item.Patrimonio)))
                ModelState.AddModelError("", $"Patrimônio inválido, repetido ou com quantidade diferente de 1: {item.Patrimonio}.");
        }

        if (!ModelState.IsValid && (!conferir || lote.Itens.Count is < 1 or > 50)) return await ReexibirLote(lote, ct);
        var ids = lote.Itens.Where(i => i.ProdutoId > 0).Select(i => i.ProdutoId).Distinct().ToArray();
        await using var transacao = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            var produtos = await _context.Produtos.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
            if (produtos.Count != ids.Length)
                ModelState.AddModelError("", "Um dos produtos deixou de existir.");

            foreach (var item in lote.Itens.Where(i => !string.IsNullOrEmpty(i.Patrimonio)))
            {
                var codigo = item.Patrimonio!;
                var ultima = await MovimentosComPatrimonio(codigo).OrderByDescending(m => m.Data)
                    .ThenByDescending(m => m.Id).FirstOrDefaultAsync(ct);
                if (ultima != null && (ultima.ProdutoId != item.ProdutoId ||
                    string.Equals(ultima.Tipo, lote.Tipo, StringComparison.OrdinalIgnoreCase)))
                    ModelState.AddModelError("", $"O patrimônio {codigo} pertence a outro produto ou já tem uma {lote.Tipo.ToLowerInvariant()} como último lançamento.");

                if (await _context.LocaisPatrimonio.AnyAsync(l => l.Patrimonio == codigo && l.TransferenciaPendenteId.HasValue, ct))
                    ModelState.AddModelError("", $"O patrimônio {codigo} tem uma transferência pendente.");
            }

            var previa = new List<PreviaSaldoLote>();
            foreach (var grupo in lote.Itens.GroupBy(i => i.ProdutoId).OrderBy(g => g.Key))
            {
                if (!produtos.TryGetValue(grupo.Key, out var produto)) continue;
                var total = grupo.Sum(i => (long)i.Quantidade);
                var previsto = lote.Tipo == "Entrada" ? produto.Estoque + total : produto.Estoque - total;
                previa.Add(new PreviaSaldoLote(produto.Nome, total, produto.Estoque, previsto));
                if (previsto is < 0 or > int.MaxValue)
                {
                    ModelState.AddModelError("", $"Saldo insuficiente ou fora do limite para {produto.Nome}.");
                    continue;
                }
                if (conferir) continue;
                produto.Estoque = (int)previsto;
                produto.Quantidade = (int)previsto;
            }

            if (!ModelState.IsValid || conferir)
            {
                if (conferir) ViewBag.PreviaLote = previa;
                await transacao.RollbackAsync(ct);
                return await ReexibirLote(lote, ct);
            }

            var data = DateTime.Now;
            var registro = new LoteMovimentacao { Responsavel = OperadorAtual, Data = data };
            foreach (var item in lote.Itens)
            {
                var movimento = new Movimentacao
                {
                    ProdutoId = item.ProdutoId, Tipo = lote.Tipo, Setor = setor, Unidade = "UN", Data = data,
                    Quantidade = item.Quantidade, Patrimonio = item.Patrimonio ?? ""
                };
                registro.Movimentacoes.Add(movimento);
                var auditoria = CriarAuditoria("LOTE", produtos[item.ProdutoId].Nome, movimento.Quantidade, movimento.Tipo, movimento.Patrimonio);
                auditoria.Motivo = "Movimentação em lote";
                _context.Auditorias.Add(auditoria);
            }
            _context.LotesMovimentacao.Add(registro);
            await _context.SaveChangesAsync(ct);
            await transacao.CommitAsync(ct);
            return lote.EmitirTermo
                ? RedirectToAction(nameof(TermoEquipamentos), new { loteId = registro.Id })
                : RedirectToAction(nameof(ComprovanteLote), new { id = registro.Id });
        }
        catch (Exception ex) when (ex is DbUpdateException or MySqlConnector.MySqlException)
        {
            await transacao.RollbackAsync(ct);
            ModelState.AddModelError("", "Não foi possível salvar o lote. Confira os saldos e tente novamente.");
            return await ReexibirLote(lote, ct);
        }
    }

    [HttpGet]
    public async Task<IActionResult> ComprovanteLote(int id, CancellationToken ct)
    {
        var lote = await _context.LotesMovimentacao.AsNoTracking().Include(l => l.Movimentacoes)
            .ThenInclude(m => m.Produto).SingleOrDefaultAsync(l => l.Id == id, ct);
        if (lote == null) return NotFound();

        var nomeCompleto = $"autorizacao-equipamentos-lote-{id}.docx";
        var nomeFolhas = $"autorizacao-equipamentos-lote-{id}-parte-";
        var nomeFolhaUnica = nomeFolhas + "1.docx";
        var cabeEmUmaFolha = lote.Movimentacoes.Count <= EquipamentosPorTermo;
        ViewBag.TermoCompletoId = await ConsultarTermosEmitidos().Where(t => t.NomeArquivo == nomeCompleto ||
                (cabeEmUmaFolha && t.NomeArquivo == nomeFolhaUnica))
            .OrderByDescending(t => t.Id).Select(t => (int?)t.Id).FirstOrDefaultAsync(ct);
        ViewBag.TemFolhasEmitidas = await ConsultarTermosEmitidos()
            .AnyAsync(t => t.NomeArquivo.StartsWith(nomeFolhas), ct);
        return View(lote);
    }

    [HttpGet]
    public async Task<IActionResult> ProdutoDoPatrimonio(string? patrimonio, CancellationToken ct)
    {
        var codigo = patrimonio?.Trim().ToUpperInvariant() ?? "";
        if (codigo.Length is < 1 or > 120) return BadRequest();
        var id = await MovimentosComPatrimonio(codigo).OrderByDescending(m => m.Data).ThenByDescending(m => m.Id)
            .Select(m => (int?)m.ProdutoId).FirstOrDefaultAsync(ct);
        id ??= await _context.Produtos.AsNoTracking().Where(p => p.Patrimonio != null && p.Patrimonio.Trim().ToUpper() == codigo)
            .OrderBy(p => p.Id).Select(p => (int?)p.Id).FirstOrDefaultAsync(ct);
        return id == null ? NotFound() : Json(new { produtoId = id, patrimonio = codigo });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = PermissoesEstoque.Estornar)]
    public async Task<IActionResult> Estornar(int id, string? motivo, CancellationToken ct, string? retorno)
    {
        motivo = motivo?.Trim();
        if (string.IsNullOrEmpty(motivo) || motivo.Length > 500)
            return VoltarEstorno(id, "Informe um motivo de até 500 caracteres.", retorno);

        await using var tx = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            var original = await _context.Movimentacoes.Include(m => m.Produto).FirstOrDefaultAsync(m => m.Id == id, ct);
            if (original?.Produto == null) return NotFound();
            if (await TemDevolucaoVinculada(original, ct))
                return VoltarEstorno(id, "A movimentação faz parte de uma devolução vinculada.", retorno);
            if (await _context.EstornosMovimentacao.AnyAsync(e => e.MovimentacaoOriginalId == id || e.MovimentacaoCompensatoriaId == id, ct))
                return VoltarEstorno(id, "Esta movimentação já está vinculada a um estorno.", retorno);

            var tipoOriginal = original.Tipo.ToUpperInvariant();
            if (tipoOriginal is not ("ENTRADA" or "SAIDA") || original.Quantidade <= 0)
                return VoltarEstorno(id, "A movimentação original não tem tipo ou quantidade válidos.", retorno);

            var patrimonio = original.Patrimonio?.Trim().ToUpperInvariant() ?? "";
            var setorCompensacao = original.Setor;
            if (patrimonio.Length > 0)
            {
                var ultima = await MovimentosComPatrimonio(patrimonio).OrderByDescending(m => m.Data).ThenByDescending(m => m.Id)
                    .Select(m => m.Id).FirstOrDefaultAsync(ct);
                if (ultima != id || await _context.LocaisPatrimonio.AnyAsync(l => l.Patrimonio == patrimonio &&
                    (l.TransferenciaPendenteId.HasValue || l.MovimentoReferenciaId == id), ct))
                    return VoltarEstorno(id, "O patrimônio já teve outra movimentação ou transferência. Confira a ficha antes de corrigir.", retorno);

                var setorAnterior = await MovimentosComPatrimonio(patrimonio).Where(m => m.Id != id)
                    .OrderByDescending(m => m.Data).ThenByDescending(m => m.Id).Select(m => m.Setor).FirstOrDefaultAsync(ct);
                if (!string.IsNullOrWhiteSpace(setorAnterior)) setorCompensacao = setorAnterior;
            }

            var tipo = tipoOriginal == "ENTRADA" ? "Saida" : "Entrada";
            var previsto = (long)original.Produto.Estoque + (tipo == "Entrada" ? original.Quantidade : -original.Quantidade);
            if (previsto is < 0 or > int.MaxValue)
                return VoltarEstorno(id, "O saldo atual não permite este estorno.", retorno);

            AtualizarEstoque(original.Produto, tipo, original.Quantidade);

            var data = DateTime.Now;
            var compensacao = new Movimentacao
            {
                ProdutoId = original.ProdutoId, Tipo = tipo, Quantidade = original.Quantidade,
                Unidade = original.Unidade, Setor = setorCompensacao, Patrimonio = patrimonio, Data = data
            };
            _context.Movimentacoes.Add(compensacao);
            var auditoria = CriarAuditoria("ESTORNO", original.Produto.Nome, original.Quantidade, tipo, patrimonio);
            auditoria.Motivo = $"Movimentação #{id}: {motivo}";
            _context.Auditorias.Add(auditoria);
            await _context.SaveChangesAsync(ct);
            _context.EstornosMovimentacao.Add(new EstornoMovimentacao
            {
                MovimentacaoOriginalId = id, MovimentacaoCompensatoriaId = compensacao.Id,
                Responsavel = OperadorAtual, Motivo = motivo, Data = data
            });
            await _context.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            TempData["MovimentacaoSucesso"] = "Estorno registrado. O lançamento original foi preservado.";
            return RedirectToAction(nameof(Details), new { id, retorno = Url.IsLocalUrl(retorno) ? retorno : null });
        }
        catch (Exception ex) when (ex is DbUpdateException or MySqlConnector.MySqlException)
        {
            await tx.RollbackAsync(ct);
            return VoltarEstorno(id, "Não foi possível estornar. Atualize os detalhes e tente novamente.", retorno);
        }
    }

    private IActionResult VoltarEstorno(int id, string erro, string? retorno)
    {
        TempData["MovimentacaoErro"] = erro;
        return RedirectToAction(nameof(Details), new { id, retorno = Url.IsLocalUrl(retorno) ? retorno : null });
    }

    private IQueryable<Movimentacao> MovimentosComPatrimonio(string codigo) =>
        _context.Movimentacoes.AsNoTracking().Where(m => m.Patrimonio != null && m.Patrimonio.Trim().ToUpper() == codigo);

    private async Task<bool> MovimentacaoProtegida(Movimentacao mov) =>
        mov.LoteMovimentacaoId.HasValue || await TemDevolucaoVinculada(mov, CancellationToken.None) ||
        await _context.EstornosMovimentacao.AnyAsync(e => e.MovimentacaoOriginalId == mov.Id || e.MovimentacaoCompensatoriaId == mov.Id);

    private async Task CarregarProdutosLote(CancellationToken ct) =>
        ViewBag.ProdutosLote = await _context.Produtos.AsNoTracking().OrderBy(p => p.Nome)
            .Select(p => new ProdutoSaldo(p.Id, p.Nome, p.Estoque)).ToListAsync(ct);

    private async Task<IActionResult> ReexibirLote(FormularioMovimentacaoLote lote, CancellationToken ct, bool conferir = false)
    {
        await CarregarProdutosLote(ct);
        if (lote.Itens.Count == 0) lote.Itens.Add(new ItemMovimentacaoLote());
        return View(nameof(Lote), lote);
    }
}
