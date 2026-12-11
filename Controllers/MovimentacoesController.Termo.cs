using System.IO.Compression;
using System.Xml.Linq;
using Estoque.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EstoqueWeb.Controllers;

public partial class MovimentacoesController
{
    internal const int EquipamentosPorTermo = 7;
    private const int LimiteSelecaoTermo = 50;

    [HttpGet]
    public async Task<IActionResult> TermoEquipamentos(int? id, int? loteId, int[]? movimentacaoIds, int pagina = 1, CancellationToken ct = default)
    {
        var selecao = movimentacaoIds ?? [];
        if (!ModelState.IsValid && selecao.Length == 0 && !id.HasValue && !loteId.HasValue)
            return BadRequest("Selecione as movimentações para o termo.");
        if (selecao.Length > 0 && (id.HasValue || loteId.HasValue || selecao.Length > LimiteSelecaoTermo ||
            selecao.Any(idSelecionado => idSelecionado <= 0) || selecao.Distinct().Count() != selecao.Length))
            return BadRequest($"Selecione até {LimiteSelecaoTermo} movimentações diferentes para o mesmo termo.");

        var itens = await ItensDoTermo(id, loteId, selecao, ct);
        if (selecao.Length != 0 && itens.Count != selecao.Length)
            return NotFound("Uma das movimentações selecionadas não está disponível.");
        if (itens.Count == 0) return NotFound();
        var primeiro = itens[0];
        return MostrarTermo(new AutorizacaoEquipamentos
        {
            Solicitacao = DateOnly.FromDateTime(DateTime.Today),
            Movimento = DateOnly.FromDateTime(primeiro.Data)
        }, itens, id, loteId, pagina, selecao);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TermoEquipamentos(int? id, int? loteId, int[]? movimentacaoIds, int pagina, AutorizacaoEquipamentos dados, CancellationToken ct)
    {
        var selecao = movimentacaoIds ?? [];
        if (!ModelState.IsValid && selecao.Length == 0 && !id.HasValue && !loteId.HasValue)
            return BadRequest("Selecione as movimentações para o termo.");
        if (selecao.Length > 0 && (id.HasValue || loteId.HasValue || selecao.Length > LimiteSelecaoTermo ||
            selecao.Any(idSelecionado => idSelecionado <= 0) || selecao.Distinct().Count() != selecao.Length))
            return BadRequest($"Selecione até {LimiteSelecaoTermo} movimentações diferentes para o mesmo termo.");

        var itens = await ItensDoTermo(id, loteId, selecao, ct);
        if (selecao.Length != 0 && itens.Count != selecao.Length)
            return NotFound("Uma das movimentações selecionadas não está disponível.");
        if (itens.Count == 0) return NotFound();
        if (!ModelState.IsValid) return MostrarTermo(dados, itens, id, loteId, pagina, selecao);

        var tipos = itens.Select(m => m.Tipo.Trim().ToUpperInvariant()).ToArray();
        if (tipos.Any(tipo => tipo is not ("ENTRADA" or "SAIDA" or "SAÍDA")))
        {
            ModelState.AddModelError("", "O termo acompanha movimentações de entrada ou saída.");
            return MostrarTermo(dados, itens, id, loteId, pagina, selecao);
        }

        var campos = new Dictionary<string, string?>
        {
            ["ORGAO"] = AutorizacaoEquipamentos.Governo + "\n" + AutorizacaoEquipamentos.Secretaria, ["SOLICITACAO"] = DataTermo(dados.Solicitacao),
            ["RESPONSAVEL"] = dados.Responsavel, ["DOCUMENTO"] = dados.Documento,
            ["ACESSO"] = dados.Acesso, ["MOVIMENTO"] = DataTermo(dados.Movimento),
            ["RETORNO"] = DataTermo(dados.Retorno), ["CHEFIA"] = dados.Chefia,
            ["AUTORIZACAO"] = DataTermo(dados.Autorizacao),
            ["ENTRADA"] = tipos.Contains("ENTRADA") ? "X" : "",
            ["SAIDA"] = tipos.Any(tipo => tipo is "SAIDA" or "SAÍDA") ? "X" : ""
        };
        var folhas = itens.Chunk(EquipamentosPorTermo).Select(grupo =>
        {
            var camposFolha = new Dictionary<string, string?>(campos);
            for (var i = 0; i < EquipamentosPorTermo; i++)
            {
                var item = grupo.ElementAtOrDefault(i);
                camposFolha[$"P{i}"] = item?.Patrimonio;
                camposFolha[$"E{i}"] = item is { Quantidade: > 1 }
                    ? $"{item.Quantidade} × {item.Produto?.Nome}" : item?.Produto?.Nome;
                camposFolha[$"M{i}"] = item == null ? null : dados.Motivo;
            }
            return camposFolha;
        }).ToArray();
        var nome = loteId.HasValue ? $"lote-{loteId}" : selecao.Length > 0 ? "selecionados" : $"movimentacao-{id}";
        var documento = PreencherModelo(folhas);
        var nomeArquivo = $"autorizacao-equipamentos-{nome}.docx";
        _context.TermosEquipamentosEmitidos.Add(new TermoEquipamentosEmitido
        {
            EmitidoEm = DateTime.Now,
            EmitidoPor = OperadorAtual,
            Responsavel = dados.Responsavel!.Trim(),
            Setor = dados.Acesso!.Trim(),
            Patrimonios = string.Join(", ", itens.Select(m => m.Patrimonio?.Trim()).Where(c => !string.IsNullOrEmpty(c))),
            NomeArquivo = nomeArquivo,
            Documento = documento
        });
        await _context.SaveChangesAsync(ct);
        return File(documento, TipoDocumentoTermo, nomeArquivo);
    }

    private const string TipoDocumentoTermo = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

    [HttpGet]
    public async Task<IActionResult> HistoricoTermos(string? patrimonio, string? responsavel, string? setor,
        DateOnly? data, int pagina = 1, CancellationToken ct = default)
    {
        const int porPagina = 25;
        patrimonio = patrimonio?.Trim() ?? "";
        responsavel = responsavel?.Trim() ?? "";
        setor = setor?.Trim() ?? "";
        if (patrimonio.Length > 120 || responsavel.Length > 75 || setor.Length > 50)
            return BadRequest("Revise o tamanho dos filtros informados.");

        var consulta = ConsultarTermosEmitidos();
        if (patrimonio.Length > 0) consulta = consulta.Where(t => t.Patrimonios.Contains(patrimonio));
        if (responsavel.Length > 0) consulta = consulta.Where(t => t.Responsavel.Contains(responsavel));
        if (setor.Length > 0) consulta = consulta.Where(t => t.Setor.Contains(setor));
        if (data.HasValue)
        {
            var dia = data.Value.ToDateTime(TimeOnly.MinValue);
            var fim = data.Value.ToDateTime(TimeOnly.MaxValue);
            consulta = consulta.Where(t => t.EmitidoEm >= dia && t.EmitidoEm <= fim);
        }

        var total = await consulta.CountAsync(ct);
        var paginas = Math.Max(1, (int)Math.Ceiling(total / (double)porPagina));
        pagina = Math.Clamp(pagina, 1, paginas);
        ViewBag.Patrimonio = patrimonio;
        ViewBag.Responsavel = responsavel;
        ViewBag.Setor = setor;
        ViewBag.Data = data?.ToString("yyyy-MM-dd");
        ViewBag.Pagina = pagina;
        ViewBag.Paginas = paginas;
        return View(await consulta.OrderByDescending(t => t.EmitidoEm).ThenByDescending(t => t.Id)
            .Skip((pagina - 1) * porPagina).Take(porPagina)
            .Select(t => new TermoEquipamentosHistoricoItem(t.Id, t.EmitidoEm, t.Responsavel, t.Setor, t.Patrimonios))
            .ToListAsync(ct));
    }

    [HttpGet]
    public async Task<IActionResult> BaixarTermoEmitido(int id, CancellationToken ct)
    {
        var termo = await ConsultarTermosEmitidos().Where(t => t.Id == id)
            .Select(t => new { t.Documento, t.NomeArquivo }).SingleOrDefaultAsync(ct);
        return termo == null ? NotFound() : File(termo.Documento, TipoDocumentoTermo, termo.NomeArquivo);
    }

    private IQueryable<TermoEquipamentosEmitido> ConsultarTermosEmitidos()
    {
        var consulta = _context.TermosEquipamentosEmitidos.AsNoTracking();
        return User.IsInRole("Admin") ? consulta : consulta.Where(t => t.EmitidoPor == OperadorAtual);
    }

    private async Task<List<Movimentacao>> ItensDoTermo(int? id, int? loteId, int[] selecao, CancellationToken ct)
    {

        var registros = _context.Movimentacoes.AsNoTracking().Include(m => m.Produto);
        if (selecao.Length > 0)
            return await registros.Where(m => selecao.Contains(m.Id)).OrderBy(m => m.Id).ToListAsync(ct);
        if (id.HasValue == loteId.HasValue) return [];
        return await registros.Where(m => loteId.HasValue ? m.LoteMovimentacaoId == loteId : m.Id == id)
            .OrderBy(m => m.Id).ToListAsync(ct);
    }

    private IActionResult MostrarTermo(AutorizacaoEquipamentos dados, IReadOnlyList<Movimentacao> itens,
        int? id, int? loteId, int pagina, int[] selecao)
    {
        ViewBag.MovimentacaoIds = selecao;
        ViewBag.Id = id;
        ViewBag.LoteId = loteId;
        ViewBag.TotalPartes = (itens.Count + EquipamentosPorTermo - 1) / EquipamentosPorTermo;
        ViewBag.Parte = PaginaTermo(itens.Count, pagina);
        ViewBag.Itens = itens;
        return View("TermoEquipamentos", dados);
    }

    private static int PaginaTermo(int total, int pagina) =>
        Math.Clamp(pagina, 1, (total + EquipamentosPorTermo - 1) / EquipamentosPorTermo);

    private static string? DataTermo(DateOnly? data) => data?.ToString("dd/MM/yyyy",
        System.Globalization.CultureInfo.InvariantCulture);

    private static byte[] PreencherModelo(IReadOnlyList<Dictionary<string, string?>> folhas)
    {
        using var modelo = typeof(MovimentacoesController).Assembly.GetManifestResourceStream("Estoque.AutorizacaoEquipamentos.docx")
            ?? throw new InvalidOperationException("Modelo da autorização de equipamentos indisponível.");
        using var resultado = new MemoryStream();
        modelo.CopyTo(resultado);
        using (var pacote = new ZipArchive(resultado, ZipArchiveMode.Update, leaveOpen: true))
        {
            const string parte = "word/document.xml";
            var original = pacote.GetEntry(parte) ?? throw new InvalidDataException("Modelo Word inválido.");
            XDocument documento;
            using (var entrada = original.Open())
                documento = XDocument.Load(entrada, LoadOptions.PreserveWhitespace);

            XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
            var corpo = documento.Root?.Element(w + "body") ?? throw new InvalidDataException("Modelo Word sem corpo.");
            var secao = corpo.Element(w + "sectPr");
            var elementos = corpo.Elements().Where(e => e.Name != w + "sectPr").ToArray();
            corpo.RemoveNodes();
            for (var indice = 0; indice < folhas.Count; indice++)
            {
                var folha = new XElement(w + "body", elementos.Select(e => new XElement(e)));
                if (folhas.Count > 1)
                {
                    var paragrafo = folha.Elements(w + "p").First();
                    var propriedades = paragrafo.Element(w + "pPr");
                    if (propriedades == null)
                    {
                        propriedades = new XElement(w + "pPr");
                        paragrafo.AddFirst(propriedades);
                    }
                    if (indice > 0) propriedades.SetElementValue(w + "pageBreakBefore", "");
                    paragrafo.Add(new XElement(w + "r", new XElement(w + "t", $"Folha {indice + 1} de {folhas.Count}")));
                }

                foreach (var texto in folha.Descendants(w + "t").ToList())
                {
                    var token = texto.Value;
                    if (!token.StartsWith("{{", StringComparison.Ordinal) || !token.EndsWith("}}", StringComparison.Ordinal) ||
                        !folhas[indice].TryGetValue(token[2..^2], out var valor)) continue;

                    var linhas = (valor?.Trim() ?? "").Split('\n');
                    texto.Value = linhas[0];
                    XNode ultimaLinha = texto;
                    foreach (var linha in linhas.Skip(1))
                    {
                        var seguinte = new XElement(w + "t", linha);
                        ultimaLinha.AddAfterSelf(new XElement(w + "br"), seguinte);
                        ultimaLinha = seguinte;
                    }
                }
                corpo.Add(folha.Elements());
            }
            if (secao != null) corpo.Add(secao);

            original.Delete();
            using var saida = pacote.CreateEntry(parte).Open();
            documento.Save(saida, SaveOptions.DisableFormatting);
        }
        return resultado.ToArray();
    }
}
