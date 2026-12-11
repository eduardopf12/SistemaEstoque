using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Estoque.Controllers;

public sealed partial class OperacoesController
{
    [HttpGet]
    public IActionResult RelatorioUnidade(string? unidade)
    {
        ViewBag.Unidade = unidade?.Trim() ?? "";
        ViewBag.Inicio = DateTime.Today.AddDays(-30).ToString("yyyy-MM-dd");
        ViewBag.Fim = DateTime.Today.ToString("yyyy-MM-dd");
        return View();
    }

    [HttpGet]
    public async Task<IActionResult> ExportarRelatorioUnidade(string? unidade, DateOnly? inicio, DateOnly? fim, CancellationToken ct)
    {
        unidade = unidade?.Trim();
        if (!ModelState.IsValid || string.IsNullOrEmpty(unidade) || unidade.Length > 120 ||
            inicio == null || fim == null || inicio > fim || fim.Value.DayNumber - inicio.Value.DayNumber > 365 ||
            fim == DateOnly.MaxValue)
        {
            ModelState.AddModelError("", "Informe um local e um período válido de até 366 dias.");
            ViewBag.Unidade = unidade ?? "";
            ViewBag.Inicio = inicio?.ToString("yyyy-MM-dd");
            ViewBag.Fim = fim?.ToString("yyyy-MM-dd");
            return View(nameof(RelatorioUnidade));
        }

        var de = inicio.Value.ToDateTime(TimeOnly.MinValue);
        var ate = fim.Value.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var local = unidade.ToUpperInvariant();
        const int limite = 5000;

        var movimentos = await banco.Movimentacoes.AsNoTracking()
            .Where(m => m.Setor != null && m.Setor.Trim().ToUpper() == local && m.Data >= de && m.Data < ate)
            .OrderBy(m => m.Data).ThenBy(m => m.Id).Take(limite + 1)
            .Select(m => new { m.Id, m.Data, m.Patrimonio, Produto = m.Produto!.Nome, m.Tipo, m.Quantidade })
            .ToListAsync(ct);
        var transferencias = await banco.TransferenciasPatrimonio.AsNoTracking()
            .Where(t => (t.Origem.Trim().ToUpper() == local && t.SolicitadaEm >= de && t.SolicitadaEm < ate) ||
                (t.Destino.Trim().ToUpper() == local && t.Estado == Estoque.Models.EstadoTransferencia.Recebida &&
                    t.EncerradaEm >= de && t.EncerradaEm < ate))
            .OrderBy(t => t.SolicitadaEm).ThenBy(t => t.Id).Take(limite + 1).ToListAsync(ct);
        if (movimentos.Count > limite || transferencias.Count > limite)
            return BadRequest("Há mais de 5.000 registros no período. Reduza o intervalo.");

        var localizacoes = await ConsultarLocalizacoes(ct);
        using var livro = new XLWorkbook();
        var resumo = livro.Worksheets.Add("Consulta");
        resumo.Cell("A1").Value = "Unidade ou setor";
        resumo.Cell("B1").Value = unidade;
        resumo.Cell("A2").Value = "Período dos eventos";
        resumo.Cell("B2").Value = $"{inicio:dd/MM/yyyy} a {fim:dd/MM/yyyy}";
        resumo.Cell("A3").Value = "Localização atual em";
        resumo.Cell("B3").Value = DateTime.Now;
        resumo.Cell("B3").Style.DateFormat.Format = "dd/mm/yyyy hh:mm";
        resumo.Column(1).Width = 26;
        resumo.Column(2).Width = 40;

        var lancamentos = CriarAba(livro, "Movimentações", "Registro", "Data", "Patrimônio", "Equipamento", "Tipo", "Quantidade");
        var linha = 2;
        foreach (var m in movimentos)
        {
            lancamentos.Cell(linha, 1).Value = m.Id;
            PreencherData(lancamentos.Cell(linha, 2), m.Data);
            lancamentos.Cell(linha, 3).Value = m.Patrimonio ?? "";
            lancamentos.Cell(linha, 4).Value = m.Produto ?? "";
            lancamentos.Cell(linha, 5).Value = m.Tipo == "Saida" ? "Saída" : m.Tipo;
            lancamentos.Cell(linha++, 6).Value = m.Quantidade;
        }

        var envios = CriarAba(livro, "Transferências", "Registro", "Data", "Patrimônio", "Evento", "Origem", "Destino", "Situação atual");
        linha = 2;
        foreach (var t in transferencias)
        {
            if (string.Equals(t.Origem.Trim(), unidade, StringComparison.OrdinalIgnoreCase) && t.SolicitadaEm >= de && t.SolicitadaEm < ate)
                EscreverEvento(t, "Envio", t.SolicitadaEm);
            if (string.Equals(t.Destino.Trim(), unidade, StringComparison.OrdinalIgnoreCase) &&
                t.Estado == Estoque.Models.EstadoTransferencia.Recebida && t.EncerradaEm is { } recebido && recebido >= de && recebido < ate)
                EscreverEvento(t, "Recebimento", recebido);
        }

        var atuais = CriarAba(livro, "Localização atual", "Patrimônio", "Equipamento", "Setor", "Unidade", "Envio pendente para");
        linha = 2;
        foreach (var item in localizacoes.Values.Where(m => string.Equals(m.Setor, unidade, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(m.Unidade, unidade, StringComparison.OrdinalIgnoreCase)).OrderBy(m => m.Codigo))
        {
            atuais.Cell(linha, 1).Value = item.Codigo;
            atuais.Cell(linha, 2).Value = item.Produto;
            atuais.Cell(linha, 3).Value = item.Setor;
            atuais.Cell(linha, 4).Value = item.Unidade ?? "";
            atuais.Cell(linha++, 5).Value = item.DestinoPendente ?? "";
        }
        using var stream = new MemoryStream();
        livro.SaveAs(stream);
        return File(stream.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "relatorio-unidade.xlsx");

        void EscreverEvento(Estoque.Models.TransferenciaPatrimonio t, string evento, DateTime data)
        {
            envios.Cell(linha, 1).Value = t.Id;
            PreencherData(envios.Cell(linha, 2), data);
            envios.Cell(linha, 3).Value = t.Patrimonio;
            envios.Cell(linha, 4).Value = evento;
            envios.Cell(linha, 5).Value = t.Origem;
            envios.Cell(linha, 6).Value = t.Destino;
            envios.Cell(linha++, 7).Value = t.Estado.ToString();
        }
    }

    private static IXLWorksheet CriarAba(XLWorkbook livro, string nome, params string[] cabecalhos)
    {
        var aba = livro.Worksheets.Add(nome);
        for (var i = 0; i < cabecalhos.Length; i++)
        {
            aba.Cell(1, i + 1).Value = cabecalhos[i];
            aba.Column(i + 1).Width = 25;
        }
        aba.Range(1, 1, 1, cabecalhos.Length).Style.Font.Bold = true;
        aba.SheetView.FreezeRows(1);
        return aba;
    }

    private static void PreencherData(IXLCell celula, DateTime data)
    {
        celula.Value = data;
        celula.Style.DateFormat.Format = "dd/mm/yyyy hh:mm";
    }
}
