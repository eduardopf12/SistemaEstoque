using ClosedXML.Excel;
using Estoque.Data;
using Estoque.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rotativa.AspNetCore;
using Rotativa.AspNetCore.Options;

namespace EstoqueWeb.Controllers
{
    [Authorize]
    public partial class MovimentacoesController : Controller
    {
        private readonly AppDbContext _context;

        public MovimentacoesController(AppDbContext context)
        {
            _context = context;
        }

        // 🔄 Atualiza estoque
        private void AtualizarEstoque(Produto produto, string tipo, int quantidade, bool reverter = false)
        {
            if (quantidade <= 0)
                throw new InvalidOperationException("A quantidade deve ser maior que zero.");

            tipo = tipo.Trim().ToLower();
            int valor = reverter ? -quantidade : quantidade;

            if (tipo == "entrada")
            {
                produto.Estoque += valor;
            }
            else if (tipo == "saida")
            {
                if (produto.Estoque - valor < 0)
                    throw new InvalidOperationException("Estoque insuficiente para realizar a saída.");
            }
            else
            {
                throw new InvalidOperationException("O tipo de movimentação é inválido.");
            }

            if (tipo == "saida")
                produto.Estoque -= valor;

            if (produto.Estoque < 0)
                produto.Estoque = 0;

            // Mantém o campo legado sincronizado até uma futura migração.
            produto.Quantidade = produto.Estoque;
        }



        // 📊 Cria auditoria
        private Auditoria CriarAuditoria(string acao, string produto, int quantidade, string tipo, string patrimonio)
        {
            return new Auditoria
            {
                Usuario = User.Identity?.Name ?? "Sistema",
                Acao = acao ?? "N/A",
                Produto = produto ?? "[Produto não informado]",
                Quantidade = quantidade,
                Tipo = tipo ?? "[Tipo não informado]",
                Patrimonio = patrimonio ?? "[Sem Patrimônio]",
                Data = DateTime.Now,
                Ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "0.0.0.0",
                Entidade = "Movimentacao"
            };
        }

        [HttpGet]
        public async Task<IActionResult> Index([FromQuery] FiltrosMovimentacoes filtros, CancellationToken cancellationToken, int pagina = 1)
        {
            ViewBag.Filtros = filtros;
            if (!ModelState.IsValid)
                return View(Array.Empty<Movimentacao>());

            const int porPagina = 25;
            var consulta = ConsultarMovimentacoes(filtros);
            var totaisPorTipo = await consulta.GroupBy(m => m.Tipo)
                .Select(g => new { Tipo = g.Key, Registros = g.Count(), Unidades = g.Sum(m => (long)m.Quantidade) })
                .ToListAsync(cancellationToken);
            var total = totaisPorTipo.Sum(t => t.Registros);
            ViewBag.TotalEntradas = totaisPorTipo.Where(t => string.Equals(t.Tipo, "Entrada", StringComparison.OrdinalIgnoreCase))
                .Sum(t => t.Unidades);
            ViewBag.TotalSaidas = totaisPorTipo.Where(t => string.Equals(t.Tipo, "Saida", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t.Tipo, "Saída", StringComparison.OrdinalIgnoreCase)).Sum(t => t.Unidades);
            var paginas = Math.Max(1, (int)Math.Ceiling(total / (double)porPagina));
            pagina = Math.Clamp(pagina, 1, paginas);
            ViewBag.TotalMovimentacoes = total;
            ViewBag.Pagina = pagina;
            ViewBag.Paginas = paginas;
            return View(await consulta.Skip((pagina - 1) * porPagina).Take(porPagina).ToListAsync(cancellationToken));
        }

        private IQueryable<Movimentacao> ConsultarMovimentacoes(FiltrosMovimentacoes filtros)
        {
            var consulta = _context.Movimentacoes.AsNoTracking().Include(m => m.Produto).AsQueryable();

            if (!string.IsNullOrWhiteSpace(filtros.Produto))
            {
                var produto = filtros.Produto.Trim().ToUpperInvariant();
                consulta = produto is "PC" or "COMPUTADOR"
                    ? consulta.Where(m => m.Produto != null
                        && !m.Produto.Nome.ToUpper().StartsWith("MONITOR")
                        && (m.Produto.Nome.ToUpper().Contains("COMPUTADOR") || m.Produto.Nome.ToUpper().Contains("DESKTOP")))
                    : consulta.Where(m => m.Produto != null && m.Produto.Nome.ToUpper().Contains(produto));
            }

            if (!string.IsNullOrEmpty(filtros.Tipo))
                consulta = filtros.Tipo == "Saida"
                    ? consulta.Where(m => m.Tipo == "Saida" || m.Tipo == "Saída")
                    : consulta.Where(m => m.Tipo == filtros.Tipo);

            if (!string.IsNullOrWhiteSpace(filtros.Setor))
            {
                var setor = filtros.Setor.Trim().Replace(" ", "").ToUpperInvariant();
                consulta = consulta.Where(m => m.Setor.Replace(" ", "").ToUpper().Contains(setor));
            }

            if (!string.IsNullOrWhiteSpace(filtros.Patrimonio))
            {
                var patrimonio = filtros.Patrimonio.Trim();
                consulta = consulta.Where(m => m.Patrimonio.Contains(patrimonio));
            }

            if (filtros.Inicio is { } inicio)
            {
                var primeiroDia = inicio.ToDateTime(TimeOnly.MinValue);
                consulta = consulta.Where(m => m.Data >= primeiroDia);
            }

            if (filtros.Fim is { } fim && fim < DateOnly.MaxValue)
            {
                var diaSeguinte = fim.AddDays(1).ToDateTime(TimeOnly.MinValue);
                consulta = consulta.Where(m => m.Data < diaSeguinte);
            }

            return consulta.OrderByDescending(m => m.Data).ThenByDescending(m => m.Id);
        }

        [HttpGet]
        public async Task<IActionResult> ExportarExcel([FromQuery] FiltrosMovimentacoes filtros, CancellationToken cancellationToken)
        {
            const int limite = 10000;
            if (!ModelState.IsValid)
                return BadRequest("Revise os filtros da movimentação antes de exportar.");

            var registros = await ConsultarMovimentacoes(filtros).Take(limite + 1).ToListAsync(cancellationToken);
            if (registros.Count > limite)
                return BadRequest("O Excel permite até 10.000 registros por exportação. Reduza o período e tente novamente.");

            using var arquivo = new XLWorkbook();
            var planilha = arquivo.Worksheets.Add("Movimentações");
            string[] titulos = ["Produto", "Tipo", "Quantidade", "Unidade", "Setor", "Patrimônio", "Data"];
            for (var i = 0; i < titulos.Length; i++)
                planilha.Cell(1, i + 1).Value = titulos[i];

            var linha = 2;
            foreach (var mov in registros)
            {
                planilha.Cell(linha, 1).Value = mov.Produto?.Nome ?? "Produto indisponível";
                planilha.Cell(linha, 2).Value = mov.Tipo == "Saida" ? "Saída" : mov.Tipo;
                planilha.Cell(linha, 3).Value = mov.Quantidade;
                planilha.Cell(linha, 4).Value = mov.Unidade;
                planilha.Cell(linha, 5).Value = mov.Setor;
                planilha.Cell(linha, 6).Value = mov.Patrimonio;
                planilha.Cell(linha, 7).Value = mov.Data;
                linha++;
            }

            var cabecalho = planilha.Range(1, 1, 1, titulos.Length);
            cabecalho.Style.Font.Bold = true;
            cabecalho.Style.Font.FontColor = XLColor.White;
            cabecalho.Style.Fill.BackgroundColor = XLColor.FromHtml("#176b5b");
            planilha.SheetView.FreezeRows(1);
            if (registros.Count > 0)
                planilha.Range(1, 1, linha - 1, titulos.Length).SetAutoFilter();

            double[] larguras = [34, 12, 14, 11, 30, 20, 22];
            for (var i = 0; i < larguras.Length; i++)
                planilha.Column(i + 1).Width = larguras[i];

            planilha.Column(7).Style.DateFormat.Format = "dd/mm/yyyy hh:mm";
            using var conteudo = new MemoryStream();
            arquivo.SaveAs(conteudo);
            return File(conteudo.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "movimentacoes.xlsx");
        }

        [HttpGet]
        public async Task<IActionResult> ExportarPdf([FromQuery] FiltrosMovimentacoes filtros,
            [FromServices] ILogger<MovimentacoesController> logger, CancellationToken cancellationToken)
        {
            const int limite = 2000;
            if (!ModelState.IsValid)
                return BadRequest("Revise os filtros da movimentação antes de exportar.");

            var registros = await ConsultarMovimentacoes(filtros).Take(limite + 1).ToListAsync(cancellationToken);
            if (registros.Count > limite)
                return BadRequest("O PDF permite até 2.000 registros por exportação. Reduza o período e tente novamente.");

            try
            {
                var relatorio = new ViewAsPdf("RelatorioPdf", registros)
                {
                    PageOrientation = Orientation.Landscape,
                    CustomSwitches = "--disable-javascript"
                };
                var pdf = await relatorio.BuildFile(ControllerContext);
                if (pdf is { Length: >= 5 } && pdf.AsSpan(0, 5).SequenceEqual("%PDF-"u8))
                    return File(pdf, "application/pdf", "movimentacoes.pdf");

                logger.LogWarning("O conversor retornou um PDF inválido para o relatório de movimentações.");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Falha na conversão do relatório de movimentações para PDF.");
            }

            ViewData["ModoImpressao"] = true;
            return View("RelatorioPdf", registros);
        }

        // ➕ Create (GET)
        [HttpGet]
        [Authorize(Policy = PermissoesEstoque.Movimentar)]
        public async Task<IActionResult> Create(bool usarUltima = false, int? produtoId = null, string? patrimonio = null, string? tipo = null)
        {
            ViewBag.Produtos = await _context.Produtos
                .Select(p => new
                {
                    p.Id,
                    p.Nome,
                    p.Foto
                })
                .ToListAsync();

            if (produtoId.HasValue)
            {
                if (!await _context.Produtos.AnyAsync(p => p.Id == produtoId.Value))
                    return NotFound();

                return View(new Movimentacao
                {
                    ProdutoId = produtoId.Value,
                    Tipo = tipo == "Entrada" ? "Entrada" : "Saida",
                    Quantidade = 1,
                    Unidade = "UN",
                    Patrimonio = patrimonio?.Trim() ?? string.Empty
                });
            }

            if (!usarUltima)
                return View(new Movimentacao { Quantidade = 1, Unidade = "UN" });

            var ultima = await _context.Movimentacoes
                .OrderByDescending(m => m.Data)
                .FirstOrDefaultAsync();

            if (ultima == null)
                return View(new Movimentacao { Quantidade = 1, Unidade = "UN" });

            // ⚠️ Reutiliza APENAS campos de contexto
            var mov = new Movimentacao
            {
                ProdutoId = ultima.ProdutoId,
                Tipo = ultima.Tipo,
                Setor = ultima.Setor,

                // 🔥 SEMPRE resetar
                Quantidade = 1,
                Unidade = ultima.Unidade,
                Patrimonio = string.Empty
            };

            ViewBag.UsandoUltima = true;
            return View(mov);
        }





        // ➕ Create (POST) com transação
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = PermissoesEstoque.Movimentar)]
        public async Task<IActionResult> Create(Movimentacao mov)
        {
            var produto = await _context.Produtos.AsNoTracking().FirstOrDefaultAsync(p => p.Id == mov.ProdutoId);
            if (produto == null)
                ModelState.AddModelError(nameof(mov.ProdutoId), "Selecione um produto válido.");

            if (mov.Tipo is not ("Entrada" or "Saida"))
                ModelState.AddModelError(nameof(mov.Tipo), "Selecione entrada ou saída.");

            if (mov.Quantidade <= 0)
                ModelState.AddModelError(nameof(mov.Quantidade), "Informe uma quantidade maior que zero.");
            else if (produto != null && mov.Tipo == "Saida" && mov.Quantidade > produto.Estoque)
                ModelState.AddModelError(nameof(mov.Quantidade), $"Estoque insuficiente. Disponível: {produto.Estoque}.");
            else if (produto != null && mov.Tipo == "Entrada" && (long)produto.Estoque + mov.Quantidade > int.MaxValue)
                ModelState.AddModelError(nameof(mov.Quantidade), "O saldo ultrapassa o limite permitido.");

            mov.Patrimonio = mov.Patrimonio?.Trim() ?? string.Empty;
            if (mov.Patrimonio.Length == 0)
                ModelState.Remove(nameof(mov.Patrimonio));



            Movimentacao? ultimaMov = null;

            if (!string.IsNullOrWhiteSpace(mov.Patrimonio))
            {
                ultimaMov = await _context.Movimentacoes
                    .Where(m => m.Patrimonio == mov.Patrimonio)
                    .OrderByDescending(m => m.Data)
                    .FirstOrDefaultAsync();
            }


            if (ultimaMov != null)
            {
                if (ultimaMov.Tipo?.Equals("Entrada", StringComparison.OrdinalIgnoreCase) == true &&
                    mov.Tipo?.Equals("Entrada", StringComparison.OrdinalIgnoreCase) == true)
                    ModelState.AddModelError("Patrimonio", "Este patrimônio já entrou. A próxima movimentação deve ser saída.");

                if (ultimaMov.Tipo?.Equals("Saida", StringComparison.OrdinalIgnoreCase) == true &&
                    mov.Tipo?.Equals("Saida", StringComparison.OrdinalIgnoreCase) == true)
                    ModelState.AddModelError("Patrimonio", "Este patrimônio já saiu. A próxima movimentação deve ser entrada.");
            }

            if (!ModelState.IsValid || produto == null)
            {
                ViewBag.Produtos = _context.Produtos.Select(p => new { p.Id, p.Nome, p.Foto }).ToList();
                return View(mov);
            }

            // 📸 Upload da foto
            if (mov.FotoUpload != null && mov.FotoUpload.Length > 0)
            {
                var pasta = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot/uploads/movimentacoes");
                if (!Directory.Exists(pasta)) Directory.CreateDirectory(pasta);

                var nomeArquivo = Guid.NewGuid() + System.IO.Path.GetExtension(mov.FotoUpload.FileName);
                var caminho = Path.Combine(pasta, nomeArquivo);

                using (var stream = new FileStream(caminho, FileMode.Create))
                    await mov.FotoUpload.CopyToAsync(stream);

                mov.Foto = nomeArquivo;
            }

            // 🔒 Transação EF Core
            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                var saldoAtual = produto.Estoque;
                AtualizarEstoque(produto, mov.Tipo, mov.Quantidade);

                var atualizados = await _context.Produtos
                    .Where(p => p.Id == produto.Id && p.Estoque == saldoAtual)
                    .ExecuteUpdateAsync(update => update
                        .SetProperty(p => p.Estoque, produto.Estoque)
                        .SetProperty(p => p.Quantidade, produto.Quantidade));
                if (atualizados == 0)
                {
                    await transaction.RollbackAsync();
                    ModelState.AddModelError(nameof(mov.Quantidade), "O saldo mudou. Confira a prévia e tente novamente.");
                    ViewBag.Produtos = await _context.Produtos.Select(p => new { p.Id, p.Nome, p.Foto }).ToListAsync();
                    return View(mov);
                }

                // 💾 Salva movimentação
                _context.Movimentacoes.Add(mov);

                // 🧾 Auditoria
                _context.Auditorias.Add(CriarAuditoria("CREATE", produto?.Nome, mov.Quantidade, mov.Tipo, mov.Patrimonio));

                // 🔄 Atualização do sistema
                _context.AtualizacoesSistema.Add(new AtualizacaoSistema
                {
                    Titulo = "Movimentação Registrada",
                    Descricao = $"🔄 Movimentação de {mov.Tipo}\nProduto: {produto?.Nome}\nPatrimônio: {mov.Patrimonio}\nQuantidade: {mov.Quantidade}",
                    Data = DateTime.Now,
                    Tipo = "movimentacao",
                    Patrimonio = mov.Patrimonio
                });

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            catch
            {
                await transaction.RollbackAsync();
                ModelState.AddModelError("", "Ocorreu um erro ao registrar a movimentação. Tente novamente.");
                ViewBag.Produtos = _context.Produtos.Select(p => new { p.Id, p.Nome, p.Foto }).ToList();
                return View(mov);
            }

            return RedirectToAction(nameof(Index));
        }

        // ✏️ Edit (POST) com transação

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = PermissoesEstoque.Movimentar)]
        public async Task<IActionResult> Edit(Movimentacao movNova)
        {
            var movAntiga = await _context.Movimentacoes
                .Include(m => m.Produto)
                .FirstOrDefaultAsync(m => m.Id == movNova.Id);

            if (movAntiga == null)
                return NotFound();
            if (await MovimentacaoProtegida(movAntiga)) return Conflict("Use o estorno para corrigir um lançamento vinculado.");

            var produtoNovo = await _context.Produtos
                .FirstOrDefaultAsync(p => p.Id == movNova.ProdutoId);

            if (produtoNovo == null)
            {
                ModelState.AddModelError("", "Produto inválido");
                ViewBag.Produtos = _context.Produtos.Select(p => new { p.Id, p.Nome, p.Foto }).ToList();
                return View(movNova);
            }

            // 🔍 SIMULAÇÃO DE ESTOQUE FINAL (ANTES DA TRANSAÇÃO)
            int estoqueSimulado = movAntiga.Produto!.Estoque;

            // reverte movimentação antiga
            if (movAntiga.Tipo.Equals("Entrada", StringComparison.OrdinalIgnoreCase))
                estoqueSimulado -= movAntiga.Quantidade;
            else
                estoqueSimulado += movAntiga.Quantidade;

            // aplica nova movimentação
            if (movNova.Tipo.Equals("Entrada", StringComparison.OrdinalIgnoreCase))
                estoqueSimulado += movNova.Quantidade;
            else
                estoqueSimulado -= movNova.Quantidade;

            // 🚫 BLOQUEIO DE ESTOQUE NEGATIVO
            if (estoqueSimulado < 0)
            {
                ModelState.AddModelError("",
                    $"Estoque insuficiente para essa alteração. Disponível: {movAntiga.Produto!.Estoque}");
                ViewBag.Produtos = _context.Produtos.Select(p => new { p.Id, p.Nome, p.Foto }).ToList();
                return View(movNova);
            }

            var alteracoes = new AlteracoesAuditoria();
            alteracoes.Comparar("Produto", movAntiga.Produto?.Nome, produtoNovo.Nome);
            alteracoes.Comparar("Tipo", movAntiga.Tipo, movNova.Tipo);
            alteracoes.Comparar("Quantidade", movAntiga.Quantidade, movNova.Quantidade);
            alteracoes.Comparar("Unidade", movAntiga.Unidade, movNova.Unidade);
            alteracoes.Comparar("Setor", movAntiga.Setor, movNova.Setor);
            alteracoes.Comparar("Patrimônio", movAntiga.Patrimonio, movNova.Patrimonio);
            if (movNova.FotoUpload?.Length > 0)
                alteracoes.Comparar("Foto", string.IsNullOrWhiteSpace(movAntiga.Foto) ? "Sem foto" : "Foto anterior", "Foto atualizada");

            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                // 🔄 Reverte estoque antigo
                AtualizarEstoque(movAntiga.Produto, movAntiga.Tipo, movAntiga.Quantidade, true);

                // 🔄 Aplica novo estoque
                AtualizarEstoque(produtoNovo, movNova.Tipo, movNova.Quantidade);

                // 📸 Upload da foto
                if (movNova.FotoUpload != null && movNova.FotoUpload.Length > 0)
                {
                    var pasta = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot/uploads/movimentacoes");
                    if (!Directory.Exists(pasta)) Directory.CreateDirectory(pasta);

                    var nomeArquivo = Guid.NewGuid() + Path.GetExtension(movNova.FotoUpload.FileName);
                    var caminho = Path.Combine(pasta, nomeArquivo);

                    using (var stream = new FileStream(caminho, FileMode.Create))
                        await movNova.FotoUpload.CopyToAsync(stream);

                    if (!string.IsNullOrEmpty(movAntiga.Foto))
                    {
                        var caminhoAntigo = Path.Combine(pasta, movAntiga.Foto);
                        if (System.IO.File.Exists(caminhoAntigo))
                            System.IO.File.Delete(caminhoAntigo);
                    }

                    movAntiga.Foto = nomeArquivo;
                }

                // 🔄 Atualiza dados da movimentação
                movAntiga.ProdutoId = movNova.ProdutoId;
                movAntiga.Tipo = movNova.Tipo;
                movAntiga.Quantidade = movNova.Quantidade;
                movAntiga.Unidade = movNova.Unidade;
                movAntiga.Setor = movNova.Setor;
                movAntiga.Patrimonio = movNova.Patrimonio;

                // 🧾 Auditoria
                var auditoria = CriarAuditoria("EDIT", produtoNovo.Nome, movNova.Quantidade, movNova.Tipo, movNova.Patrimonio);
                auditoria.Motivo = alteracoes.Formatar();
                _context.Auditorias.Add(auditoria);

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            catch
            {
                await transaction.RollbackAsync();
                ModelState.AddModelError("", "Erro ao editar a movimentação. Tente novamente.");
                ViewBag.Produtos = _context.Produtos.Select(p => new { p.Id, p.Nome, p.Foto }).ToList();
                return View(movNova);
            }

            return RedirectToAction(nameof(Index));
        }


        [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = PermissoesEstoque.Estornar)]
        public async Task<IActionResult> Delete(int id, string? motivo, string? retorno, CancellationToken ct)
        {
            motivo = motivo?.Trim();
            if (string.IsNullOrEmpty(motivo) || motivo.Length > 500)
                return VoltarEstorno(id, "Informe um motivo de até 500 caracteres para excluir.", retorno);

            try
            {
                await using var transacao = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
                var mov = await _context.Movimentacoes.Include(m => m.Produto).SingleOrDefaultAsync(m => m.Id == id, ct);
                if (mov == null) return NotFound();
                if (await MovimentacaoProtegida(mov))
                    return VoltarEstorno(id, "Lançamentos em lote ou vinculados a um estorno são protegidos.", retorno);

                var tipo = mov.Tipo?.Trim().ToUpperInvariant();
                if (mov.Produto == null || mov.Quantidade <= 0 || tipo is not ("ENTRADA" or "SAIDA" or "SAÍDA"))
                    return VoltarEstorno(id, "Confira o produto, o tipo e a quantidade antes de excluir.", retorno);

                var saldo = (long)mov.Produto.Estoque + (tipo == "ENTRADA" ? -mov.Quantidade : mov.Quantidade);
                if (saldo is < 0 or > int.MaxValue)
                    return VoltarEstorno(id, "O saldo atual não permite excluir esta movimentação.", retorno);

                var vinculo = await ReatribuirReferenciaTransferencia(mov, ct);
                if (vinculo.Erro != null)
                    return VoltarEstorno(id, vinculo.Erro, retorno);

                mov.Produto.Estoque = (int)saldo;
                mov.Produto.Quantidade = (int)saldo;
                var auditoria = CriarAuditoria("DELETE", mov.Produto.Nome, mov.Quantidade, mov.Tipo!, mov.Patrimonio);
                auditoria.Usuario = OperadorAtual;
                auditoria.Motivo = $"Movimentação #{id}, de {mov.Data:dd/MM/yyyy HH:mm}, setor {mov.Setor}. Motivo da exclusão: {motivo}";
                if (vinculo.NovaReferencia is { } referencia)
                    auditoria.Motivo += referencia > 0
                        ? $" Referência das transferências atualizada para a movimentação #{referencia}."
                        : " Referência desvinculada de transferências canceladas.";
                _context.Auditorias.Add(auditoria);
                _context.Movimentacoes.Remove(mov);
                await _context.SaveChangesAsync(ct);
                await transacao.CommitAsync(ct);
            }
            catch (Exception ex) when (ex is DbUpdateException or System.Data.Common.DbException)
            {
                return VoltarEstorno(id, "Não foi possível excluir. Atualize a ficha e confira o saldo antes de tentar novamente.", retorno);
            }

            TempData["MovimentacaoSucesso"] = "Movimentação excluída. O saldo foi ajustado e o motivo ficou registrado na auditoria.";
            return Url.IsLocalUrl(retorno) ? LocalRedirect(retorno!) : RedirectToAction(nameof(Index));
        }

        private async Task<(int? NovaReferencia, string? Erro)> ReatribuirReferenciaTransferencia(
            Movimentacao mov, CancellationToken ct)
        {
            var transferencias = await _context.TransferenciasPatrimonio
                .Where(t => t.MovimentoReferenciaId == mov.Id).ToListAsync(ct);
            var locais = await _context.LocaisPatrimonio
                .Where(l => l.MovimentoReferenciaId == mov.Id).ToListAsync(ct);
            if (transferencias.Count == 0 && locais.Count == 0) return (null, null);

            var codigo = mov.Patrimonio?.Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(codigo) ||
                transferencias.Any(t => !string.Equals(t.Patrimonio, codigo, StringComparison.OrdinalIgnoreCase)) ||
                locais.Any(l => !string.Equals(l.Patrimonio, codigo, StringComparison.OrdinalIgnoreCase)))
                return (null, "O patrimônio da movimentação diverge do vínculo da transferência. Confira os registros.");

            var vigentes = transferencias.Where(t => t.Estado != EstadoTransferencia.Cancelada).ToArray();
            if (vigentes.Length == 0)
            {
                if (locais.Any(l => l.TransferenciaPendenteId != null))
                    return (null, "Há um envio pendente vinculado ao patrimônio. Confira o histórico de transferências.");
                foreach (var t in transferencias) t.MovimentoReferenciaId = 0;
                _context.LocaisPatrimonio.RemoveRange(locais);
                return (0, null);
            }

            var historico = MovimentosComPatrimonio(codigo);
            var anterior = await historico
                .Where(m => m.Data < mov.Data || (m.Data == mov.Data && m.Id < mov.Id))
                .OrderByDescending(m => m.Data).ThenByDescending(m => m.Id)
                .Select(m => new { m.Id, m.ProdutoId, m.Setor }).FirstOrDefaultAsync(ct);
            if (anterior == null || anterior.ProdutoId != mov.ProdutoId)
                return (null, "Não há uma movimentação anterior do mesmo produto para manter a transferência. Se o envio pendente também estiver incorreto, cancele-o em Operações → Transferências e tente novamente.");

            var primeiroEnvio = vigentes.OrderBy(t => t.SolicitadaEm).ThenBy(t => t.Id).First();
            if (!string.Equals(anterior.Setor?.Trim(), primeiroEnvio.Origem.Trim(), StringComparison.OrdinalIgnoreCase))
                return (null, "O setor do lançamento anterior difere da origem da transferência. Confira o histórico antes de excluir.");

            foreach (var t in transferencias) t.MovimentoReferenciaId = anterior.Id;
            foreach (var local in locais)
            {
                local.MovimentoReferenciaId = anterior.Id;
                local.Versao++;
            }
            return (anterior.Id, null);
        }

        // 📄 Detalhes de uma movimentação
        [HttpGet]
        public async Task<IActionResult> Details(int id, CancellationToken ct, string? retorno)
        {
            var mov = await _context.Movimentacoes.AsNoTracking().Include(m => m.Produto)
                .FirstOrDefaultAsync(m => m.Id == id, ct);
            if (mov == null) return NotFound();

            var vinculo = await _context.EstornosMovimentacao.AsNoTracking()
                .FirstOrDefaultAsync(e => e.MovimentacaoOriginalId == id || e.MovimentacaoCompensatoriaId == id, ct);
            string? anterior = null;
            string? seguinte = null;
            if (!string.IsNullOrWhiteSpace(mov.Patrimonio))
            {
                var historico = MovimentosComPatrimonio(mov.Patrimonio.Trim().ToUpperInvariant());
                anterior = await historico.Where(m => m.Data < mov.Data || (m.Data == mov.Data && m.Id < id))
                    .OrderByDescending(m => m.Data).ThenByDescending(m => m.Id).Select(m => m.Setor).FirstOrDefaultAsync(ct);
                seguinte = await historico.Where(m => m.Data > mov.Data || (m.Data == mov.Data && m.Id > id))
                    .OrderBy(m => m.Data).ThenBy(m => m.Id).Select(m => m.Setor).FirstOrDefaultAsync(ct);
            }

            ViewBag.RetornoLista = Url.IsLocalUrl(retorno) ? retorno : null;
            return View(new DetalhesMovimentacao(mov, vinculo, anterior, seguinte));
        }

        // ✏️ Edit (GET)
        [Authorize(Policy = PermissoesEstoque.Movimentar)]
        public async Task<IActionResult> Edit(int id)
        {
            var mov = await _context.Movimentacoes
                .Include(m => m.Produto)
                .FirstOrDefaultAsync(m => m.Id == id);

            if (mov == null)
                return NotFound();

            if (await MovimentacaoProtegida(mov)) return Conflict("Use o estorno para corrigir um lançamento vinculado.");
            ViewBag.Produtos = _context.Produtos.Select(p => new { p.Id, p.Nome, p.Foto }).ToList();
            return View(mov);
        }
        [HttpGet]
        public async Task<IActionResult> HistoricoPatrimonio(int? produtoId, string? patrimonio, CancellationToken cancellationToken)
        {
            patrimonio = patrimonio?.Trim();
            if (string.IsNullOrEmpty(patrimonio) && !produtoId.HasValue)
                return BadRequest();

            var consulta = _context.Movimentacoes.AsNoTracking().Include(m => m.Produto).AsQueryable();
            if (!string.IsNullOrEmpty(patrimonio))
            {
                consulta = consulta.Where(m => m.Patrimonio == patrimonio);
                ViewBag.TituloHistorico = $"Histórico do patrimônio {patrimonio}";
            }
            else
            {
                var produto = await _context.Produtos.Where(p => p.Id == produtoId)
                    .Select(p => p.Nome).FirstOrDefaultAsync(cancellationToken);
                if (produto == null)
                    return NotFound();

                consulta = consulta.Where(m => m.ProdutoId == produtoId);
                ViewBag.TituloHistorico = $"Histórico de {produto}";
            }

            var movimentacoes = await consulta.OrderByDescending(m => m.Data).ThenByDescending(m => m.Id)
                .Take(100).ToListAsync(cancellationToken);
            return View(movimentacoes);
        }

        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        [HttpGet]
        public async Task<IActionResult> ObterQuantidadeDisponivel(int produtoId)
        {
            var produto = await _context.Produtos
                .Where(p => p.Id == produtoId)
                .Select(p => (int?)p.Estoque)
                .FirstOrDefaultAsync();

            return produto.HasValue ? Json(produto.Value) : NotFound();
        }







    }
}
