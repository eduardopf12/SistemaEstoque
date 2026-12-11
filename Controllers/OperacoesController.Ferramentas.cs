using System.Data;
using System.IO.Compression;
using ClosedXML.Excel;
using Estoque.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Estoque.Controllers;

public sealed partial class OperacoesController
{
    [HttpGet, Authorize(Roles = "Admin")]
    public IActionResult Importacao() => View();

    [HttpGet, Authorize(Roles = "Admin")]
    public IActionResult PlanilhaModelo()
    {
        using var livro = new XLWorkbook();
        var planilha = livro.AddWorksheet("Produtos");
        var colunas = new[] { "ID", "Nome", "Descrição", "Estoque mínimo", "Patrimônio" };
        for (var i = 0; i < colunas.Length; i++)
            planilha.Cell(1, i + 1).Value = colunas[i];
        planilha.Range(1, 1, 1, colunas.Length).Style.Font.Bold = true;
        planilha.Column(2).Width = 38;
        planilha.Column(3).Width = 50;
        planilha.Column(4).Width = 20;
        planilha.Column(5).Width = 22;
        planilha.Column(5).Style.NumberFormat.Format = "@";
        using var saida = new MemoryStream();
        livro.SaveAs(saida);
        return File(saida.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "modelo-produtos.xlsx");
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Admin"), RequestSizeLimit(3_000_000)]
    public async Task<IActionResult> AnalisarPlanilha(IFormFile? arquivo, [FromServices] IMemoryCache cache, CancellationToken ct)
    {
        if (arquivo == null || arquivo.Length is <= 0 or > 2_000_000 ||
            !Path.GetExtension(arquivo.FileName).Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
            return Voltar(nameof(Importacao), "Selecione uma planilha .xlsx de até 2 MB.");

        var linhas = new List<LinhaProdutoImportacao>();
        var erros = new List<string>();
        using var conteudo = new MemoryStream();
        await arquivo.CopyToAsync(conteudo, ct);
        try
        {
            using (var zip = new ZipArchive(conteudo, ZipArchiveMode.Read, leaveOpen: true))
            {
                if (zip.Entries.Count > 150 || zip.Entries.Sum(e => (decimal)e.Length) > 12_000_000)
                    return Voltar(nameof(Importacao), "A planilha contém conteúdo demais. Use o modelo com até 200 linhas.");
            }
            conteudo.Position = 0;
            using var livro = new XLWorkbook(conteudo);
            var planilha = livro.Worksheets.First();
            string[] cabecalho = ["ID", "Nome", "Descrição", "Estoque mínimo", "Patrimônio"];
            if (cabecalho.Where((coluna, i) => !CampoIgual(coluna, planilha.Cell(1, i + 1).GetString())).Any())
                return Voltar(nameof(Importacao), "Use a ordem e os títulos de coluna da planilha modelo.");

            var ultima = planilha.LastRowUsed()?.RowNumber() ?? 1;
            if (ultima > 201)
                return Voltar(nameof(Importacao), "A planilha aceita até 200 produtos por importação.");

            for (var i = 2; i <= ultima; i++)
            {
                var celulas = Enumerable.Range(1, 5).Select(c => planilha.Cell(i, c)).ToArray();
                if (celulas.All(c => c.IsEmpty())) continue;
                if (celulas.Any(c => c.HasFormula))
                {
                    erros.Add($"Linha {i}: substitua fórmulas por valores.");
                    continue;
                }

                var campos = celulas.Select(c => c.GetString().Trim()).ToArray();
                var id = 0;
                if ((campos[0].Length > 0 && (!int.TryParse(campos[0], out id) || id <= 0)) ||
                    campos[1].Length is 0 or > 200 || campos[2].Length > 2000 ||
                    !int.TryParse(campos[3], out var minimo) || minimo < 1 || campos[4].Length > 120)
                {
                    erros.Add($"Linha {i}: revise o ID, o nome, o estoque mínimo (pelo menos 1) e os limites dos campos.");
                    continue;
                }

                linhas.Add(new LinhaProdutoImportacao(i, id > 0 ? id : null,
                    new DadosProdutoImportacao(campos[1], NuloSeVazio(campos[2]), minimo, NuloSeVazio(campos[4])), null));
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or FormatException or InvalidOperationException
            or IOException or System.Xml.XmlException or DocumentFormat.OpenXml.Packaging.OpenXmlPackageException)
        {
            return Voltar(nameof(Importacao), "Não foi possível ler a planilha. Baixe o modelo e salve novamente em .xlsx.");
        }

        if (linhas.Count == 0) erros.Add("Nenhum produto válido foi encontrado.");
        MarcarDuplicados(linhas.Where(l => l.Id.HasValue).GroupBy(l => l.Id!.Value.ToString()), "ID", erros);
        MarcarDuplicados(linhas.GroupBy(l => l.Dados.Nome, StringComparer.OrdinalIgnoreCase), "nome", erros);
        MarcarDuplicados(linhas.Where(l => l.Dados.Patrimonio != null)
            .GroupBy(l => l.Dados.Patrimonio!, StringComparer.OrdinalIgnoreCase), "patrimônio", erros);

        var ids = linhas.Where(l => l.Id.HasValue).Select(l => l.Id!.Value).Distinct().ToArray();
        var atuais = await banco.Produtos.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        for (var i = 0; i < linhas.Count; i++)
        {
            var linha = linhas[i];
            if (linha.Id is { } id)
            {
                if (!atuais.TryGetValue(id, out var atual))
                    erros.Add($"Linha {linha.Linha}: produto de ID {id} não encontrado.");
                else
                    linhas[i] = linha with { Anterior = Capturar(atual) };
            }
        }
        erros.AddRange(await ConflitosImportacao(linhas, ct));

        var previa = new PreviaImportacao(Guid.NewGuid(), Responsavel, linhas, erros);
        if (erros.Count == 0) cache.Set(previa.Token, previa, TimeSpan.FromMinutes(15));
        return View(nameof(Importacao), previa);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Admin")]
    public async Task<IActionResult> AplicarImportacao(Guid token, [FromServices] IMemoryCache cache, CancellationToken ct)
    {
        if (!cache.TryGetValue<PreviaImportacao>(token, out var previa) || previa == null || previa.Usuario != Responsavel)
            return Voltar(nameof(Importacao), "A prévia expirou. Analise a planilha novamente.");
        if (!previa.IniciarAplicacao())
            return Voltar(nameof(Importacao), "Essa prévia já está sendo aplicada.");

        try
        {
            await using var transacao = await banco.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            if ((await ConflitosImportacao(previa.Linhas, ct)).Count > 0)
                return Voltar(nameof(Importacao), "Os dados mudaram depois da prévia. Analise a planilha novamente.");

            foreach (var linha in previa.Linhas)
            {
                var produto = linha.Id is { } id ? await banco.Produtos.FindAsync([id], ct) : new Produto();
                if (produto == null || (linha.Anterior != null && Capturar(produto) != linha.Anterior))
                    return Voltar(nameof(Importacao), $"Produto da linha {linha.Linha} mudou. Analise a planilha novamente.");

                produto.Nome = linha.Dados.Nome;
                produto.Descricao = linha.Dados.Descricao;
                produto.EstoqueMinimo = linha.Dados.Minimo;
                produto.Patrimonio = linha.Dados.Patrimonio;
                if (!linha.Id.HasValue) banco.Produtos.Add(produto);
                RegistrarAuditoria(linha.Id.HasValue ? "IMPORTACAO_UPDATE" : "IMPORTACAO_CREATE", produto.Nome, 0,
                    $"Importação da planilha, linha {linha.Linha}.");
            }

            await banco.SaveChangesAsync(ct);
            await transacao.CommitAsync(ct);
            cache.Remove(token);
            return Voltar(nameof(Importacao), $"{previa.Linhas.Count} produtos importados.");
        }
        catch (DbUpdateException)
        {
            return Voltar(nameof(Importacao), "O cadastro mudou durante a importação. Verifique a planilha e tente novamente.");
        }
        finally { previa.LiberarAplicacao(); }
    }

    private async Task<List<string>> ConflitosImportacao(IReadOnlyList<LinhaProdutoImportacao> linhas, CancellationToken ct)
    {
        var nomes = linhas.Select(l => l.Dados.Nome.ToUpperInvariant()).Distinct().ToArray();
        var patrimonios = linhas.Where(l => l.Dados.Patrimonio != null).Select(l => l.Dados.Patrimonio!.ToUpperInvariant()).Distinct().ToArray();
        var existentes = await banco.Produtos.AsNoTracking()
            .Where(p => nomes.Contains(p.Nome.ToUpper()) || (p.Patrimonio != null && patrimonios.Contains(p.Patrimonio.ToUpper())))
            .Select(p => new { p.Id, p.Nome, p.Patrimonio }).ToListAsync(ct);
        return linhas.Where(l => existentes.Any(p => p.Id != l.Id &&
              (CampoIgual(p.Nome, l.Dados.Nome) || (l.Dados.Patrimonio != null && CampoIgual(p.Patrimonio, l.Dados.Patrimonio)))))
            .Select(l => $"Linha {l.Linha}: nome ou patrimônio já vinculado a outro produto.").ToList();
    }

    private static void MarcarDuplicados(IEnumerable<IGrouping<string, LinhaProdutoImportacao>> grupos, string campo, List<string> erros)
    {
        foreach (var grupo in grupos.Where(g => g.Count() > 1))
            erros.Add($"Linhas {string.Join(", ", grupo.Select(l => l.Linha))}: {campo} duplicado na planilha.");
    }

    private static DadosProdutoImportacao Capturar(Produto p) => new(p.Nome, p.Descricao, p.EstoqueMinimo, p.Patrimonio);
    private static string? NuloSeVazio(string texto) => texto.Length == 0 ? null : texto;
    private static bool CampoIgual(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
