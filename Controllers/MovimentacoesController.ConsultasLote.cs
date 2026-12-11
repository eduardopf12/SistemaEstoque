using System.Data;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using Estoque.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EstoqueWeb.Controllers;

public partial class MovimentacoesController
{
    [HttpGet, Authorize(Policy = PermissoesEstoque.Movimentar)]
    public async Task<IActionResult> DevolucoesPendentes(string? unidade, string? patrimonio, DateOnly? desde,
        int pagina = 1, CancellationToken ct = default, bool concluidas = false)
    {
        unidade = unidade?.Trim() ?? "";
        patrimonio = patrimonio?.Trim().ToUpperInvariant() ?? "";
        if (unidade.Length > 120 || patrimonio.Length > 120 || !ModelState.IsValid) return BadRequest("Revise os filtros.");

        var consulta = concluidas
            ? _context.Movimentacoes.AsNoTracking().Where(m => m.SaidaOriginalId.HasValue)
            : ConsultarDevolucoesPendentes(_context);
        if (unidade.Length > 0) consulta = consulta.Where(m => m.Setor.Contains(unidade));
        if (patrimonio.Length > 0) consulta = consulta.Where(m => m.Patrimonio.ToUpper().Contains(patrimonio));
        if (desde is { } data)
        {
            var inicio = data.ToDateTime(TimeOnly.MinValue);
            consulta = consulta.Where(m => m.Data >= inicio);
        }

        const int tamanho = 30;
        var total = await consulta.CountAsync(ct);
        var paginas = Math.Max(1, (int)Math.Ceiling(total / (double)tamanho));
        pagina = Math.Clamp(pagina, 1, paginas);
        var itens = await consulta.Include(m => m.Produto).OrderByDescending(m => m.Data).ThenByDescending(m => m.Id)
            .Skip((pagina - 1) * tamanho).Take(tamanho).ToListAsync(ct);
        ViewBag.Concluidas = concluidas;
        if (!concluidas)
        {
            ViewBag.Situacoes = (await ClassificarDevolucoes(itens, ct)).ToDictionary(i => i.SaidaId);
            var lotes = itens.Where(m => m.LoteMovimentacaoId.HasValue).Select(m => m.LoteMovimentacaoId!.Value).Distinct().ToArray();
            var registros = _context.Movimentacoes.AsNoTracking();
            var contagens = await registros.Where(m => m.LoteMovimentacaoId.HasValue && lotes.Contains(m.LoteMovimentacaoId.Value) &&
                    (m.Tipo.Trim().ToUpper() == "SAIDA" || m.Tipo.Trim().ToUpper() == "SAÍDA") &&
                    m.Patrimonio != null && m.Patrimonio.Trim() != "" && m.Quantidade == 1)
                .Select(m => new { Lote = m.LoteMovimentacaoId!.Value, Devolvido = registros.Any(d => d.SaidaOriginalId == m.Id) })
                .ToListAsync(ct);
            ViewBag.ResumoLotes = contagens.GroupBy(m => m.Lote).ToDictionary(g => g.Key,
                g => $"{g.Count(m => m.Devolvido)} de {g.Count()} devolvidos");
        }
        ViewBag.Unidade = unidade;
        ViewBag.Patrimonio = patrimonio;
        ViewBag.Desde = desde?.ToString("yyyy-MM-dd");
        ViewBag.Total = total;
        ViewBag.Pagina = pagina;
        ViewBag.Paginas = paginas;
        return View(itens);
    }

    internal static IQueryable<Movimentacao> ConsultarDevolucoesPendentes(Estoque.Data.AppDbContext contexto)
    {
        var registros = contexto.Movimentacoes.AsNoTracking();
        return registros.Where(m =>
            (m.Tipo.Trim().ToUpper() == "SAIDA" || m.Tipo.Trim().ToUpper() == "SAÍDA") &&
            m.Patrimonio != null && m.Patrimonio.Trim() != "" && m.Quantidade == 1 &&
            !registros.Any(outro => outro.SaidaOriginalId == m.Id ||
                (outro.Patrimonio != null && outro.Patrimonio.Trim().ToUpper() == m.Patrimonio.Trim().ToUpper() &&
                 (outro.Data > m.Data || (outro.Data == m.Data && outro.Id > m.Id)))) &&
            !contexto.EstornosMovimentacao.Any(e => e.MovimentacaoOriginalId == m.Id || e.MovimentacaoCompensatoriaId == m.Id));
    }

    [HttpGet, Authorize(Policy = PermissoesEstoque.Movimentar)]
    public async Task<IActionResult> CorrigirProdutosEmLote(CancellationToken ct) =>
        await MostrarCorrecaoLote(new CorrecaoProdutoLote(), ct);

    [HttpGet, Authorize(Policy = PermissoesEstoque.Movimentar)]
    public async Task<IActionResult> PatrimoniosParaCorrecao(int produtoOrigemId, CancellationToken ct)
    {
        if (produtoOrigemId <= 0) return BadRequest();

        var registros = _context.Movimentacoes.AsNoTracking()
            .Where(m => m.Patrimonio != null && m.Patrimonio.Trim() != "");
        var mysql = _context.Database.IsMySql();
        var itens = await registros.Where(m => m.ProdutoId == produtoOrigemId &&
                !registros.Any(outro => outro.Patrimonio.Trim().ToUpper() == m.Patrimonio.Trim().ToUpper() &&
                    (outro.Data > m.Data || (outro.Data == m.Data && outro.Id > m.Id))))
            .OrderBy(m => m.Patrimonio).ThenBy(m => m.Id)
                        .Select(m => new
            {
                codigo = m.Patrimonio.Trim().ToUpper(), setor = m.Setor,
                historico = registros.Count(r => r.Patrimonio.Trim().ToUpper() == m.Patrimonio.Trim().ToUpper()),
                outroProduto = registros.Any(r => r.Patrimonio.Trim().ToUpper() == m.Patrimonio.Trim().ToUpper() && r.ProdutoId != m.ProdutoId),
                transferencia = _context.TransferenciasPatrimonio.Any(t => mysql
                    ? EF.Functions.Collate(t.Patrimonio.Trim().ToUpper(), "utf8mb4_bin") ==
                        EF.Functions.Collate(m.Patrimonio.Trim().ToUpper(), "utf8mb4_bin")
                    : t.Patrimonio.Trim().ToUpper() == m.Patrimonio.Trim().ToUpper()),
                estorno = registros.Any(r => r.Patrimonio.Trim().ToUpper() == m.Patrimonio.Trim().ToUpper() &&
                    _context.EstornosMovimentacao.Any(e => e.MovimentacaoOriginalId == r.Id || e.MovimentacaoCompensatoriaId == r.Id)),
                devolucao = registros.Any(r => r.Patrimonio.Trim().ToUpper() == m.Patrimonio.Trim().ToUpper() && r.SaidaOriginalId.HasValue),
                invalido = registros.Any(r => r.Patrimonio.Trim().ToUpper() == m.Patrimonio.Trim().ToUpper() &&
                    (r.Quantidade != 1 || (r.Tipo.Trim().ToUpper() != "ENTRADA" && r.Tipo.Trim().ToUpper() != "SAIDA" && r.Tipo.Trim().ToUpper() != "SAÍDA")))
            }).ToListAsync(ct);
        return Json(itens.Select(i => new
        {
            i.codigo, i.setor, i.historico,
            impedimento = i.estorno ? "Vínculo com estorno"
                : i.transferencia ? "Histórico de transferências"
                : i.devolucao ? "Devolução vinculada"
                : i.outroProduto ? "Histórico com mais de um produto"
                : i.invalido ? "Lançamento com tipo ou quantidade incompatível" : null
        }));
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = PermissoesEstoque.Movimentar)]
    public async Task<IActionResult> CorrigirProdutosEmLote(CorrecaoProdutoLote dados, string? confirmar, CancellationToken ct)
    {
        var codigos = (dados.Patrimonios ?? "").Split(['\r', '\n', ',', ';', '\t'],
            StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(c => c.ToUpperInvariant()).ToArray();
        var motivo = dados.Motivo?.Trim();
        if (!ModelState.IsValid || codigos.Length is < 1 or > 50 || dados.ProdutoOrigemId is not > 0 || dados.ProdutoOrigemId == dados.NovoProdutoId || codigos.Any(c => c.Length > 120) ||
            codigos.Distinct(StringComparer.Ordinal).Count() != codigos.Length || dados.NovoProdutoId < 1 ||
            string.IsNullOrWhiteSpace(motivo) || motivo.Length > 500)
        {
            ModelState.AddModelError("", "Escolha produtos diferentes, marque de 1 a 50 patrimônios da origem e informe o motivo.");
            return await MostrarCorrecaoLote(dados, ct);
        }

        try
        {
            await using var tx = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var destino = await _context.Produtos.FindAsync([dados.NovoProdutoId], ct);
            if (destino == null)
            {
                ModelState.AddModelError("", "O produto escolhido não está disponível.");
                return await MostrarCorrecaoLote(dados, ct);
            }

            var movimentos = await _context.Movimentacoes.Include(m => m.Produto)
                .Where(m => m.Patrimonio != null && codigos.Contains(m.Patrimonio.Trim().ToUpper()))
                .OrderByDescending(m => m.Data).ThenByDescending(m => m.Id).ToListAsync(ct);
            var porCodigo = movimentos.ToLookup(m => m.Patrimonio.Trim().ToUpperInvariant(), StringComparer.Ordinal);
            var alteracoes = new List<Movimentacao>();
            var efeitos = new Dictionary<int, (Produto Produto, long Variacao)> { [destino.Id] = (destino, 0) };
            var revisao = new List<CorrecaoProdutoLoteItem>();
            foreach (var codigo in codigos)
            {
                var mov = porCodigo[codigo].FirstOrDefault();
                if (mov?.Produto == null)
                {
                    revisao.Add(new(codigo, null, null, "Movimentação ou produto não encontrado."));
                    continue;
                }

                var historico = porCodigo[codigo].Reverse().ToArray();
                var erro = mov.ProdutoId != dados.ProdutoOrigemId
                    ? "A movimentação mais recente não pertence ao produto de origem selecionado."
                    : historico.Length == 1 ? await ImpedimentoCorrecaoProduto(mov, ct)
                    : !dados.CorrigirHistorico ? "Há outras movimentações. Ative a correção do histórico completo."
                    : await ImpedimentoCorrecaoHistorico(codigo, historico, mov.ProdutoId, ct);
                revisao.Add(new(codigo, mov.Id, mov.Produto.Nome, erro, historico));
                if (erro != null) continue;

                var efeito = historico.Sum(item => string.Equals(item.Tipo.Trim(), "Entrada", StringComparison.OrdinalIgnoreCase)
                    ? (long)item.Quantidade : -(long)item.Quantidade);
                var atual = efeitos.GetValueOrDefault(mov.ProdutoId, (Produto: mov.Produto, Variacao: 0L));
                efeitos[mov.ProdutoId] = (mov.Produto, atual.Variacao - efeito);
                efeitos[destino.Id] = (destino, efeitos[destino.Id].Variacao + efeito);
                alteracoes.AddRange(historico);
            }

            var saldos = efeitos.Values.OrderBy(p => p.Produto.Id).Select(p =>
                new PreviaSaldoLote(p.Produto.Nome, p.Variacao, p.Produto.Estoque, p.Produto.Estoque + p.Variacao)).ToArray();
            if (saldos.Any(p => p.SaldoPrevisto is < 0 or > int.MaxValue))
                ModelState.AddModelError("", "A correção deixaria um dos saldos fora do limite.");

            var assinatura = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("|",
                efeitos.Values.OrderBy(p => p.Produto.Id).Select(p => $"{p.Produto.Id}:{p.Produto.Estoque}:{p.Variacao}")
                    .Concat(alteracoes.Select(m => $"{m.Id}:{m.ProdutoId}:{m.Tipo}:{m.Quantidade}"))
                    .Prepend($"{dados.ProdutoOrigemId}:{destino.Id}:{dados.CorrigirHistorico}:{motivo}")))));
            var apto = ModelState.IsValid && revisao.All(i => i.Erro == null);
            ViewBag.Revisao = revisao;
            ViewBag.Saldos = saldos;
            ViewBag.Confirmacao = apto ? assinatura : null;

            if (!apto || confirmar != assinatura)
            {
                if (apto && confirmar != null)
                    ModelState.AddModelError("", "Os dados mudaram após a prévia. Confira os saldos e confirme novamente.");
                return await MostrarCorrecaoLote(dados, ct);
            }

            foreach (var mov in alteracoes)
            {
                var anterior = mov.Produto!;
                var auditoria = CriarAuditoria("EDIT", destino.Nome, mov.Quantidade, mov.Tipo, mov.Patrimonio);
                auditoria.Motivo = $"Correção em lote da movimentação #{mov.Id}. {motivo}\n" +
                    $"Alterações:\nProduto: {anterior.Nome} (#{anterior.Id}) → {destino.Nome} (#{destino.Id})";
                _context.Auditorias.Add(auditoria);
                mov.ProdutoId = destino.Id;
            }
            foreach (var (produto, variacao) in efeitos.Values)
                produto.Quantidade = produto.Estoque = (int)(produto.Estoque + variacao);

            await _context.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            TempData["CorrecaoLoteSucesso"] = $"{alteracoes.Count} movimentações corrigidas.";
            return RedirectToAction(nameof(CorrigirProdutosEmLote));
        }
        catch (Exception ex) when (ex is DbUpdateException or DbException)
        {
            _context.ChangeTracker.Clear();
            ViewBag.Confirmacao = null;
            ModelState.AddModelError("", "A correção não foi concluída. Gere uma nova prévia.");
            return await MostrarCorrecaoLote(dados, ct);
        }
    }

    private async Task<string?> ImpedimentoCorrecaoHistorico(string codigo, IReadOnlyList<Movimentacao> historico,
        int origemId, CancellationToken ct)
    {
        if (historico.Any(m => m.ProdutoId != origemId || m.Produto == null || m.Quantidade != 1 ||
                m.Tipo.Trim().ToUpperInvariant() is not ("ENTRADA" or "SAIDA" or "SAÍDA")))
            return "A sequência contém produtos diferentes ou lançamentos incompatíveis.";

        var ids = historico.Select(m => m.Id).ToArray();
        if (await _context.EstornosMovimentacao.AnyAsync(e => ids.Contains(e.MovimentacaoOriginalId) ||
                ids.Contains(e.MovimentacaoCompensatoriaId), ct))
            return "A sequência está vinculada a um estorno.";

        if (historico.Any(m => m.SaidaOriginalId.HasValue) || await _context.Movimentacoes.AnyAsync(m =>
                m.SaidaOriginalId.HasValue && ids.Contains(m.SaidaOriginalId.Value), ct))
            return "A sequência inclui uma devolução vinculada.";

        if (await _context.TransferenciasPatrimonio.AnyAsync(t => t.Patrimonio.Trim().ToUpper() == codigo ||
                ids.Contains(t.MovimentoReferenciaId), ct))
            return "A sequência inclui uma transferência.";

        return null;
    }

    private async Task<IActionResult> MostrarCorrecaoLote(CorrecaoProdutoLote dados, CancellationToken ct)
    {
        ViewBag.Produtos = await _context.Produtos.AsNoTracking().OrderBy(p => p.Nome)
            .Select(p => new ProdutoSaldo(p.Id, p.Nome, p.Estoque)).ToListAsync(ct);
        return View(nameof(CorrigirProdutosEmLote), dados);
    }
}
