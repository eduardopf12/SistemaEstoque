using System.Text.RegularExpressions;
using Estoque.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Estoque.Controllers;

public sealed partial class OperacoesController
{
    [HttpGet]
    public async Task<IActionResult> PatrimoniosDuplicados(string? busca, bool somenteProdutosDiferentes,
        int pagina = 1, CancellationToken ct = default)
    {
        busca = busca?.Trim() ?? "";
        if (!ModelState.IsValid || busca.Length > 120) return BadRequest("Informe uma busca válida de até 120 caracteres.");

        var movimentos = await banco.Movimentacoes.AsNoTracking()
            .Where(m => m.Patrimonio != null && m.Patrimonio.Trim() != "")
            .GroupBy(m => new { Codigo = m.Patrimonio.Trim().ToUpper(), m.ProdutoId })
            .Select(g => new { g.Key.Codigo, g.Key.ProdutoId, Total = g.Count(), MovimentoId = g.Max(m => m.Id) })
            .ToListAsync(ct);

        var catalogo = await banco.Produtos.AsNoTracking()
            .Select(p => new { p.Id, p.Nome, p.Patrimonio }).ToListAsync(ct);
        var nomes = catalogo.ToDictionary(p => p.Id, p => p.Nome);
        var vinculos = movimentos.Select(m => new VinculoPatrimonioDuplicado(m.Codigo,
                m.ProdutoId, nomes.GetValueOrDefault(m.ProdutoId, "Produto indisponível"), m.Total, m.MovimentoId))
            .Concat(catalogo.Where(p => !string.IsNullOrWhiteSpace(p.Patrimonio))
                .Select(p => new VinculoPatrimonioDuplicado(p.Patrimonio!.Trim().ToUpperInvariant(), p.Id, p.Nome, 0, null)));

        var encontrados = vinculos.GroupBy(v => ChavePossivelDuplicata(v.Codigo), StringComparer.Ordinal)
            .Where(g => g.Select(v => v.Codigo).Distinct(StringComparer.Ordinal).Skip(1).Any())
            .Select(g => new PossivelPatrimonioDuplicado(g.Key, g.OrderBy(v => v.Codigo, StringComparer.Ordinal)
                .ThenBy(v => v.Produto).ThenByDescending(v => v.QuantidadeMovimentacoes).ToArray(),
                g.Select(v => v.ProdutoId).Distinct().Skip(1).Any()))
            .Where(g => (!somenteProdutosDiferentes || g.ProdutosDiferentes) &&
                (busca.Length == 0 || g.Referencia.Contains(busca, StringComparison.OrdinalIgnoreCase) ||
                 g.Vinculos.Any(v => v.Codigo.Contains(busca, StringComparison.OrdinalIgnoreCase) ||
                                     v.Produto.Contains(busca, StringComparison.OrdinalIgnoreCase))))
            .OrderByDescending(g => g.ProdutosDiferentes).ThenBy(g => g.Referencia, StringComparer.Ordinal).ToArray();

        const int tamanho = 25;
        var paginas = Math.Max(1, (int)Math.Ceiling(encontrados.Length / (double)tamanho));
        pagina = Math.Clamp(pagina, 1, paginas);
        return View(new PatrimoniosDuplicadosDados(busca, somenteProdutosDiferentes, encontrados.Length,
            pagina, paginas, encontrados.Skip((pagina - 1) * tamanho).Take(tamanho).ToArray()));
    }

    internal static string ChavePossivelDuplicata(string codigo)
    {
        // Os formatos usados nos memorandos preservam prefixo de dois dígitos e sufixo de cinco.
        if (Regex.IsMatch(codigo, @"^[0-9]{2}0{7}[0-9]{5}$"))
            return codigo[..2] + "-" + codigo[9..];
        if (Regex.IsMatch(codigo, @"^[0-9]{2}-?[0-9]{4,5}$"))
            return codigo[..2] + "-" + codigo[2..].TrimStart('-').PadLeft(5, '0');
        return codigo;
    }
}
