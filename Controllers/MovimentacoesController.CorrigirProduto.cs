using System.Data;
using Estoque.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EstoqueWeb.Controllers;

public partial class MovimentacoesController
{
    [HttpGet, Authorize(Policy = PermissoesEstoque.Movimentar)]
    public async Task<IActionResult> CorrigirProduto(int id, string? retorno, CancellationToken ct)
    {
        var mov = await _context.Movimentacoes.AsNoTracking().Include(m => m.Produto)
            .SingleOrDefaultAsync(m => m.Id == id, ct);
        if (mov?.Produto == null) return NotFound();

        var erro = await ImpedimentoCorrecaoProduto(mov, ct);
        if (erro != null) return VoltarEstorno(id, erro, retorno);

        ViewBag.RetornoLista = Url.IsLocalUrl(retorno) ? retorno : null;
        ViewBag.Produtos = await _context.Produtos.AsNoTracking().Where(p => p.Id != mov.ProdutoId)
            .OrderBy(p => p.Nome).ThenBy(p => p.Id).Select(p => new ProdutoSaldo(p.Id, p.Nome, p.Estoque)).ToListAsync(ct);
        return View(mov);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = PermissoesEstoque.Movimentar)]
    public async Task<IActionResult> CorrigirProduto(int id, int produtoAtualId, int novoProdutoId,
        string? motivo, string? retorno, CancellationToken ct)
    {
        motivo = motivo?.Trim();
        if (string.IsNullOrEmpty(motivo) || motivo.Length > 500 || novoProdutoId <= 0 || novoProdutoId == produtoAtualId)
            return VoltarEstorno(id, "Escolha outro produto e informe um motivo de até 500 caracteres.", retorno);

        try
        {
            await using var transacao = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var mov = await _context.Movimentacoes.Include(m => m.Produto).SingleOrDefaultAsync(m => m.Id == id, ct);
            if (mov?.Produto == null) return NotFound();
            if (mov.ProdutoId != produtoAtualId)
                return VoltarEstorno(id, "O produto já foi alterado. Confira os detalhes e tente novamente.", retorno);

            var erro = await ImpedimentoCorrecaoProduto(mov, ct);
            if (erro != null) return VoltarEstorno(id, erro, retorno);

            var novo = await _context.Produtos.FindAsync([novoProdutoId], ct);
            if (novo == null) return VoltarEstorno(id, "O produto escolhido não está mais disponível.", retorno);

            var antigo = mov.Produto;
            var efeito = string.Equals(mov.Tipo?.Trim(), "Entrada", StringComparison.OrdinalIgnoreCase)
                ? (long)mov.Quantidade : -(long)mov.Quantidade;
            var saldoAntigo = antigo.Estoque - efeito;
            var saldoNovo = novo.Estoque + efeito;
            if (saldoAntigo is < 0 or > int.MaxValue || saldoNovo is < 0 or > int.MaxValue)
                return VoltarEstorno(id, "A correção deixaria um dos saldos negativo ou acima do limite. Confira os saldos antes de tentar novamente.", retorno);

            var alteracoes = new AlteracoesAuditoria();
            alteracoes.Comparar("Produto", $"{antigo.Nome} (#{antigo.Id})", $"{novo.Nome} (#{novo.Id})");
            alteracoes.Comparar($"Saldo do produto #{antigo.Id}", antigo.Estoque, (int)saldoAntigo);
            alteracoes.Comparar($"Saldo do produto #{novo.Id}", novo.Estoque, (int)saldoNovo);
            var auditoria = CriarAuditoria("EDIT", novo.Nome, mov.Quantidade, mov.Tipo, mov.Patrimonio);
            auditoria.Motivo = $"Correção do produto na movimentação #{id}. {motivo}\n{alteracoes.Formatar()}";

            antigo.Quantidade = antigo.Estoque = (int)saldoAntigo;
            novo.Quantidade = novo.Estoque = (int)saldoNovo;
            mov.ProdutoId = novo.Id;
            _context.Auditorias.Add(auditoria);
            await _context.SaveChangesAsync(ct);
            await transacao.CommitAsync(ct);
        }
        catch (Exception ex) when (ex is DbUpdateException or MySqlConnector.MySqlException)
        {
            return VoltarEstorno(id, "Não foi possível concluir a correção. Atualize os detalhes e tente novamente.", retorno);
        }

        TempData["MovimentacaoSucesso"] = "Produto corrigido. Os saldos foram atualizados e a alteração foi registrada na auditoria.";
        return RedirectToAction(nameof(Details), new { id, retorno = Url.IsLocalUrl(retorno) ? retorno : null });
    }

    private async Task<string?> ImpedimentoCorrecaoProduto(Movimentacao mov, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(mov.Patrimonio) || mov.Quantidade <= 0 ||
            mov.Tipo?.Trim().ToUpperInvariant() is not ("ENTRADA" or "SAIDA" or "SAÍDA"))
            return "A correção exige uma entrada ou saída válida com patrimônio.";

        if (await _context.EstornosMovimentacao.AnyAsync(e => e.MovimentacaoOriginalId == mov.Id || e.MovimentacaoCompensatoriaId == mov.Id, ct))
            return "Esta movimentação está vinculada a um estorno.";

        if (await TemDevolucaoVinculada(mov, ct))
            return "Esta movimentação faz parte de uma devolução vinculada.";

        var codigo = mov.Patrimonio.Trim().ToUpperInvariant();
        if (await MovimentosComPatrimonio(codigo).AnyAsync(m => m.Id != mov.Id, ct) ||
            await _context.TransferenciasPatrimonio.AnyAsync(t => t.Patrimonio == codigo || t.MovimentoReferenciaId == mov.Id, ct))
            return "Este patrimônio possui outras movimentações ou transferências. Confira o histórico antes de corrigir o vínculo.";

        return null;
    }
}
