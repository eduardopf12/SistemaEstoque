using Estoque.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Estoque.Controllers;

public sealed partial class OperacoesController
{
    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = PermissoesEstoque.Conferir)]
    public async Task<IActionResult> ContarPatrimonios(int id, string? setor, string? patrimonios, CancellationToken ct)
    {
        setor = setor?.Trim();
        if (string.IsNullOrEmpty(setor) || setor.Length > 120 || string.IsNullOrWhiteSpace(patrimonios) || patrimonios.Length > 6100)
            return Voltar(nameof(Conferencia), "Informe um setor e até 50 patrimônios, um por linha.", id);

        var codigos = patrimonios.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (codigos.Length is < 1 or > 50 || codigos.Any(c => c.Length > 120))
            return Voltar(nameof(Conferencia), "Informe até 50 patrimônios de até 120 caracteres cada.", id);

        var conferencia = await banco.ConferenciasInventario.Include(c => c.Contagens).SingleOrDefaultAsync(c => c.Id == id, ct);
        if (conferencia == null) return NotFound();
        if (conferencia.Estado != EstadoConferencia.Contagem)
            return Voltar(nameof(Conferencia), "A conferência não aceita mais contagens.", id);

        var ids = new List<int>();
        foreach (var texto in codigos)
        {
            var codigo = NormalizarPatrimonio(texto);
            var produtoId = await MovimentosDoPatrimonio(codigo).OrderByDescending(m => m.Data).ThenByDescending(m => m.Id)
                .Select(m => (int?)m.ProdutoId).FirstOrDefaultAsync(ct);
            produtoId ??= await banco.Produtos.AsNoTracking().Where(p => p.Patrimonio != null && p.Patrimonio.Trim().ToUpper() == codigo)
                .OrderBy(p => p.Id).Select(p => (int?)p.Id).FirstOrDefaultAsync(ct);
            if (!produtoId.HasValue)
                return Voltar(nameof(Conferencia), $"Patrimônio {codigo} não encontrado. Nenhuma contagem da lista foi registrada.", id);
            ids.Add(produtoId.Value);
        }

        var produtos = await banco.Produtos.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        if (produtos.Count != ids.Distinct().Count())
            return Voltar(nameof(Conferencia), "Um dos produtos deixou de existir. Revise os patrimônios e tente novamente.", id);

        foreach (var grupo in ids.GroupBy(p => p))
        {
            var produto = produtos[grupo.Key];
            AtualizarContagem(conferencia, produto, setor, grupo.Count());
        }
        conferencia.Versao++;
        return await SalvarRetornando(nameof(Conferencia), $"{ids.Count} patrimônio(s) contado(s) em {setor}.", ct, id);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = PermissoesEstoque.Conferir)]
    public async Task<IActionResult> ConferirDivergenciasQr(int id, string? setor, string? patrimonios, CancellationToken ct)
    {
        setor = setor?.Trim();
        if (string.IsNullOrWhiteSpace(setor) || setor.Length > 120 || (patrimonios?.Length ?? 0) > 6100)
            return Voltar(nameof(Conferencia), "Informe um local e até 50 patrimônios.", id);
        var leituras = (patrimonios ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(NormalizarPatrimonio).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (leituras.Count > 50 || leituras.Contains(""))
            return Voltar(nameof(Conferencia), "Use até 50 patrimônios de até 120 caracteres.", id);
        if (!await banco.ConferenciasInventario.AnyAsync(c => c.Id == id && c.Estado == EstadoConferencia.Contagem, ct))
            return NotFound();

        var locais = await ConsultarLocalizacoes(ct);
        var esperados = locais.Values.Where(m => string.Equals(m.Setor, setor, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(m.Unidade, setor, StringComparison.OrdinalIgnoreCase)).OrderBy(m => m.Codigo).ToArray();
        var codigosEsperados = esperados.Select(m => m.Codigo).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var foraDoLocal = leituras.Except(codigosEsperados, StringComparer.OrdinalIgnoreCase).OrderBy(c => c)
            .Where(locais.ContainsKey).Select(c => locais[c]).ToArray();
        var semLocalizacao = leituras.Where(c => !locais.ContainsKey(c)).OrderBy(c => c).ToArray();
        return View("DivergenciasConferenciaQr", new DivergenciasConferenciaQr(id, setor, esperados.Length,
            esperados.Count(m => leituras.Contains(m.Codigo)), esperados.Where(m => !leituras.Contains(m.Codigo)).ToArray(),
            foraDoLocal, semLocalizacao));
    }

    private void AtualizarContagem(ConferenciaInventario conferencia, Produto produto, string setor, int quantidade)
    {
        var anteriores = conferencia.Contagens.Where(c => c.ProdutoId == produto.Id).ToArray();
        var contagem = anteriores.FirstOrDefault(c => c.Setor.Equals(setor, StringComparison.OrdinalIgnoreCase));
        if (contagem == null)
        {
            contagem = new ContagemInventario
            {
                ProdutoId = produto.Id, ProdutoNome = produto.Nome, Setor = setor,
                SaldoInicial = anteriores.FirstOrDefault()?.SaldoInicial ?? produto.Estoque
            };
            conferencia.Contagens.Add(contagem);
        }
        contagem.Quantidade = quantidade;
        contagem.ContadoPor = Responsavel;
        contagem.ContadoEm = DateTime.Now;
    }
}
