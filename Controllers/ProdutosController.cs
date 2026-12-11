using Estoque.Models;
using Estoque.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace EstoqueWeb.Controllers
{
    [Authorize]
    public class ProdutosController : Controller
    {
        private readonly AppDbContext _context;

        public ProdutosController(AppDbContext context)
        {
            _context = context;
        }

        // 📊 REGISTRAR AUDITORIA DE PRODUTO
        private void RegistrarAuditoriaProduto(
    Produto produto,
    string acao,
    string? motivo = null
)
        {
            var fotoAuditoria = CopiarFotoParaAuditoria(produto.Foto);

            var auditoria = new Auditoria
            {
                Usuario = User.Identity?.Name ?? "Sistema",
                Acao = acao,
                Produto = produto.Nome,
                Quantidade = produto.Estoque,
                Tipo = "Produto",
                Entidade = "Produto",
                Patrimonio = "-",
                Motivo = motivo,
                Data = DateTime.Now,
                Ip = HttpContext.Connection.RemoteIpAddress?.ToString(),

                // 🔥 IMAGEM HISTÓRICA
                FotoAuditoria = fotoAuditoria
            };

            _context.Auditorias.Add(auditoria);
            _context.SaveChanges();
        }



        // 📋 LISTAGEM
        public IActionResult Index(string? estoque = null)
        {
            ViewBag.FiltroEstoqueBaixo = estoque == "baixo";
            var produtos = _context.Produtos.AsNoTracking().OrderBy(p => p.Nome).ThenBy(p => p.Id).ToList();
            return View(produtos);
        }

        // ➕ CREATE
        [Authorize(Policy = PermissoesEstoque.Movimentar)]
        public IActionResult Create()
        {
            return View();
        }

        // ➕ CREATE POST
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = PermissoesEstoque.Movimentar)]
        public async Task<IActionResult> Create(Produto produto)
        {
            if (!ModelState.IsValid)
                return View(produto);

            if (produto.Estoque < 0)
                ModelState.AddModelError(nameof(produto.Estoque), "O estoque não pode ser negativo.");

            if (!ModelState.IsValid)
                return View(produto);

            produto.Quantidade = produto.Estoque;

            // 📸 UPLOAD DA FOTO
            if (produto.FotoUpload != null && produto.FotoUpload.Length > 0)
            {
                var pasta = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot/uploads/produtos");
                if (!Directory.Exists(pasta))
                    Directory.CreateDirectory(pasta);

                var nomeArquivo = Guid.NewGuid() + Path.GetExtension(produto.FotoUpload.FileName);
                var caminho = Path.Combine(pasta, nomeArquivo);

                using var stream = new FileStream(caminho, FileMode.Create);
                await produto.FotoUpload.CopyToAsync(stream);

                produto.Foto = nomeArquivo;
            }

            // 💾 SALVA PRODUTO
            _context.Produtos.Add(produto);
            await _context.SaveChangesAsync();

            // 🧾 ATUALIZAÇÃO DO SISTEMA
            _context.AtualizacoesSistema.Add(new AtualizacaoSistema
            {
                Titulo = "Produto cadastrado",
                ProdutoNome = produto.Nome,
                Descricao = $"Produto '{produto.Nome}' foi criado no sistema.",
                Data = DateTime.Now,
                Tipo = "Produto"
            });

            await _context.SaveChangesAsync();

            // 📊 AUDITORIA
            RegistrarAuditoriaProduto(produto, "CREATE");

            TempData["Sucesso"] = $"Produto '{produto.Nome}' cadastrado com sucesso!";
            return RedirectToAction(nameof(Index));
        }

        // ✏️ EDIT GET
        [Authorize(Policy = PermissoesEstoque.Movimentar)]
        public IActionResult Edit(int id)
        {
            var produto = _context.Produtos.Find(id);
            if (produto == null) return NotFound();

            return View(produto);
        }

        // ✏️ EDIT POST
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = PermissoesEstoque.Movimentar)]
        public async Task<IActionResult> Edit(Produto produto)
        {
            var produtoDb = _context.Produtos.FirstOrDefault(p => p.Id == produto.Id);
            if (produtoDb == null) return NotFound();

            produto.Estoque = produtoDb.Estoque;
            produto.Foto = produtoDb.Foto;
            if (!ModelState.IsValid)
                return View(produto);

            var alteracoes = new AlteracoesAuditoria();
            alteracoes.Comparar("Nome", produtoDb.Nome, produto.Nome);
            alteracoes.Comparar("Descrição", produtoDb.Descricao, produto.Descricao);
            alteracoes.Comparar("Estoque mínimo", produtoDb.EstoqueMinimo, produto.EstoqueMinimo);
            if (produto.FotoUpload?.Length > 0)
                alteracoes.Comparar("Foto", string.IsNullOrWhiteSpace(produtoDb.Foto) ? "Sem foto" : "Foto anterior", "Foto atualizada");
            produtoDb.Nome = produto.Nome;
            produtoDb.Descricao = produto.Descricao;
            produtoDb.EstoqueMinimo = produto.EstoqueMinimo;

            // 📸 Atualiza foto
            if (produto.FotoUpload != null && produto.FotoUpload.Length > 0)
            {
                var pasta = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot/uploads/produtos");
                if (!Directory.Exists(pasta))
                    Directory.CreateDirectory(pasta);

                var nomeArquivo = Guid.NewGuid() + Path.GetExtension(produto.FotoUpload.FileName);
                var caminho = Path.Combine(pasta, nomeArquivo);

                using var stream = new FileStream(caminho, FileMode.Create);
                await produto.FotoUpload.CopyToAsync(stream);

                if (!string.IsNullOrEmpty(produtoDb.Foto))
                {
                    var fotoAntiga = Path.Combine(pasta, produtoDb.Foto);
                    if (System.IO.File.Exists(fotoAntiga))
                        System.IO.File.Delete(fotoAntiga);
                }

                produtoDb.Foto = nomeArquivo;
            }

            await _context.SaveChangesAsync();

            RegistrarAuditoriaProduto(
                produtoDb,
                "EDIT",
                alteracoes.Formatar()
            );

            TempData["Sucesso"] = $"Produto '{produto.Nome}' atualizado com sucesso!";
            return RedirectToAction(nameof(Index));
        }

        // 🗑️ DELETE
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = PermissoesEstoque.Movimentar)]
        public IActionResult Delete(int id)
        {
            var produto = _context.Produtos.Find(id);
            if (produto == null)
                return NotFound();

            if (produto.Estoque > 0)
            {
                TempData["Erro"] = $"Não é possível excluir '{produto.Nome}' pois ainda possui estoque.";
                return RedirectToAction(nameof(Index));
            }

            RegistrarAuditoriaProduto(produto, "DELETE");

            if (!string.IsNullOrEmpty(produto.Foto))
            {
                var pasta = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot/uploads/produtos");
                var caminhoFoto = Path.Combine(pasta, produto.Foto);
                if (System.IO.File.Exists(caminhoFoto))
                    System.IO.File.Delete(caminhoFoto);
            }

            _context.Produtos.Remove(produto);
            _context.SaveChanges();

            TempData["Sucesso"] = $"Produto '{produto.Nome}' excluído com sucesso!";
            return RedirectToAction(nameof(Index));
        }

        // 🖼️ REMOVER FOTO
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = PermissoesEstoque.Movimentar)]
        public async Task<IActionResult> RemoverFoto(int id)
        {
            var produto = _context.Produtos.FirstOrDefault(p => p.Id == id);
            if (produto == null) return NotFound();

            if (!string.IsNullOrEmpty(produto.Foto))
            {
                var pasta = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot/uploads/produtos");
                var caminho = Path.Combine(pasta, produto.Foto);
                if (System.IO.File.Exists(caminho))
                    System.IO.File.Delete(caminho);

                produto.Foto = null;
                await _context.SaveChangesAsync();

                RegistrarAuditoriaProduto(produto, "REMOVE_FOTO");
            }

            return RedirectToAction(nameof(Edit), new { id });
        }

        // 🔻 ZERAR ESTOQUE
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = PermissoesEstoque.Movimentar)]
        public async Task<IActionResult> ZerarEstoque(int id, int? novaQuantidade, string? motivo)
        {
            if (string.IsNullOrWhiteSpace(motivo))
            {
                TempData["Erro"] = "Informe o motivo do ajuste.";
                return RedirectToAction(nameof(Index));
            }

            if (!ModelState.IsValid || novaQuantidade is null or < 0)
            {
                TempData["Erro"] = "Informe um saldo inteiro igual ou maior que zero.";
                return RedirectToAction(nameof(Index));
            }

            var produto = _context.Produtos.FirstOrDefault(p => p.Id == id);
            if (produto == null) return NotFound();

            var estoqueAnterior = produto.Estoque;
            produto.Estoque = novaQuantidade.Value;
            produto.Quantidade = novaQuantidade.Value;

            _context.Auditorias.Add(new Auditoria
            {
                Usuario = User.Identity?.Name ?? "Sistema",
                Acao = "AJUSTE DE ESTOQUE",
                Produto = produto.Nome,
                Quantidade = novaQuantidade.Value,
                Tipo = "Produto",
                Entidade = "Produto",        // ✅ ESSENCIAL
                Motivo = $"Saldo anterior: {estoqueAnterior}. Novo saldo: {novaQuantidade.Value}. Motivo: {motivo.Trim()}",
                Patrimonio = "-",
                Data = DateTime.Now,
                FotoAuditoria = CopiarFotoParaAuditoria(produto.Foto),

                Ip = HttpContext.Connection.RemoteIpAddress?.ToString()
            });


            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                TempData["Erro"] = "O saldo mudou durante o ajuste. Confira o saldo atual e tente novamente.";
                return RedirectToAction(nameof(Index));
            }

            TempData["Sucesso"] = $"Saldo de '{produto.Nome}' ajustado para {novaQuantidade.Value}.";
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> Detalhes(int id, CancellationToken ct)
        {
            var produto = await _context.Produtos.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct);
            if (produto == null) return NotFound();

            ViewBag.UltimasMovimentacoes = await _context.Movimentacoes.AsNoTracking()
                .Where(m => m.ProdutoId == id).OrderByDescending(m => m.Data).ThenByDescending(m => m.Id)
                .Take(5).ToListAsync(ct);
            var identificadas = _context.Movimentacoes.AsNoTracking().Where(m => m.Patrimonio != null && m.Patrimonio.Trim().Length > 0);
            var ultimasEntradas = await identificadas.Where(m => m.ProdutoId == id && m.Tipo.ToUpper() == "ENTRADA" &&
                !identificadas.Any(posterior => posterior.Patrimonio.Trim().ToUpper() == m.Patrimonio.Trim().ToUpper() &&
                    (posterior.Data > m.Data || (posterior.Data == m.Data && posterior.Id > m.Id))))
                .OrderBy(m => m.Patrimonio).Select(m => new PatrimonioEmEstoque(m.Patrimonio.Trim().ToUpper(), m.Data))
                .ToListAsync(ct);
            ViewBag.PatrimoniosEmEstoque = ultimasEntradas;
            return View(produto);
        }

        [HttpGet]
        public async Task<IActionResult> Buscar(string? termo, CancellationToken cancellationToken)
        {
            termo = termo?.Trim() ?? string.Empty;
            if (termo.Length > 120)
            {
                ModelState.AddModelError(nameof(termo), "Use até 120 caracteres para buscar.");
                return View(new BuscaEstoqueViewModel(termo, [], null));
            }

            if (termo.Length == 0)
                return View(new BuscaEstoqueViewModel(termo, [], null));

            var produtos = await _context.Produtos.AsNoTracking()
                .Where(p => p.Nome.Contains(termo) || (p.Patrimonio != null && p.Patrimonio.Contains(termo)))
                .OrderByDescending(p => p.Patrimonio == termo)
                .ThenBy(p => p.Nome)
                .ThenBy(p => p.Id)
                .Take(21)
                .ToListAsync(cancellationToken);

            var codigoPatrimonio = termo.ToUpperInvariant();
            var ultimaMovimentacao = await _context.Movimentacoes.AsNoTracking()
                .Include(m => m.Produto)
                .Where(m => m.Patrimonio != null && m.Patrimonio.Trim().ToUpper() == codigoPatrimonio)
                .OrderByDescending(m => m.Data)
                .ThenByDescending(m => m.Id)
                .FirstOrDefaultAsync(cancellationToken);

            ViewBag.EquipamentoTi = await _context.EquipamentosTi.AsNoTracking()
                .SingleOrDefaultAsync(e => e.Patrimonio == codigoPatrimonio, cancellationToken);
            return View(new BuscaEstoqueViewModel(termo, produtos, ultimaMovimentacao));
        }

        // 🔍 AUTOCOMPLETE
        [HttpGet]
        public JsonResult BuscarProdutos(string? term)
        {
            term ??= string.Empty;
            var produtos = _context.Produtos
                .Where(p => p.Nome.Contains(term))
                .Select(p => new { id = p.Id, label = p.Nome, value = p.Nome })
                .Take(10)
                .ToList();

            return Json(produtos);
        }
        private string? CopiarFotoParaAuditoria(string? nomeFotoProduto)
        {
            if (string.IsNullOrEmpty(nomeFotoProduto))
                return null;

            var pastaProdutos = Path.Combine(
                Directory.GetCurrentDirectory(),
                "wwwroot/uploads/produtos"
            );

            var origem = Path.Combine(pastaProdutos, nomeFotoProduto);

            if (!System.IO.File.Exists(origem))
                return null;

            var pastaAuditoria = Path.Combine(
                Directory.GetCurrentDirectory(),
                "wwwroot/uploads/auditoria"
            );

            if (!Directory.Exists(pastaAuditoria))
                Directory.CreateDirectory(pastaAuditoria);

            var nomeAuditoria = $"{Guid.NewGuid()}_{nomeFotoProduto}";
            var destino = Path.Combine(pastaAuditoria, nomeAuditoria);

            System.IO.File.Copy(origem, destino, true);

            return nomeAuditoria;
        }

    }
}
