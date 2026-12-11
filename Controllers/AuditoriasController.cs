using Estoque.Data;
using Estoque.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EstoqueWeb.Controllers
{
    [Authorize]
    public class AuditoriasController : Controller
    {
        private readonly AppDbContext _context;

        public AuditoriasController(AppDbContext context)
        {
            _context = context;
        }

        [HttpGet, Authorize(Roles = "Admin")]
        public async Task<IActionResult> Index(string? usuario, string? acao, string? entidade,
            DateOnly? inicio, DateOnly? fim, int pagina = 1, CancellationToken ct = default, string? patrimonio = null)
        {
            const int porPagina = 25;
            usuario = usuario?.Trim() ?? "";
            acao = acao?.Trim() ?? "";
            entidade = entidade?.Trim() ?? "";
            patrimonio = patrimonio?.Trim().ToUpperInvariant() ?? "";
            if (usuario.Length > 160 || acao.Length > 100 || entidade.Length > 100 || patrimonio.Length > 120)
                ModelState.AddModelError("", "Os filtros de texto ultrapassam o tamanho permitido.");
            if (inicio.HasValue && fim.HasValue && inicio > fim)
                ModelState.AddModelError("", "A data inicial deve ser anterior ou igual à data final.");

            var baseAuditoria = _context.Auditorias.AsNoTracking();
            var acoes = await baseAuditoria.Select(a => a.Acao).Where(a => a != "").Distinct().OrderBy(a => a).ToListAsync(ct);
            var entidades = await baseAuditoria.Select(a => a.Entidade).Where(e => e != "").Distinct().OrderBy(e => e).ToListAsync(ct);

            if (!ModelState.IsValid)
                return View(new PainelAuditoria([], acoes, entidades, usuario, acao, entidade, inicio, fim, 0, 1, 1, patrimonio));

            var consulta = baseAuditoria;
            if (patrimonio.Length > 0)
            {
                var chave = Estoque.Controllers.OperacoesController.ChavePossivelDuplicata(patrimonio);
                if (System.Text.RegularExpressions.Regex.IsMatch(chave, @"^[0-9]{2}-[0-9]{5}$"))
                {
                    var prefixo = chave[..2];
                    var sufixo = chave[3..];
                    var curto = sufixo.TrimStart('0');
                    var variantes = new[] { patrimonio, chave, prefixo + "-" + curto, prefixo + curto,
                        prefixo + sufixo, prefixo + "0000000" + sufixo };
                    consulta = consulta.Where(a => a.Patrimonio != null && variantes.Contains(a.Patrimonio.Trim().ToUpper()));
                }
                else
                {
                    consulta = consulta.Where(a => a.Patrimonio != null && a.Patrimonio.ToUpper().Contains(patrimonio));
                }
            }
            if (usuario.Length > 0) consulta = consulta.Where(a => a.Usuario.Contains(usuario));
            if (acao.Length > 0) consulta = consulta.Where(a => a.Acao == acao);
            if (entidade.Length > 0) consulta = consulta.Where(a => a.Entidade == entidade);
            if (inicio is { } primeiraData)
            {
                var primeiroDia = primeiraData.ToDateTime(TimeOnly.MinValue);
                consulta = consulta.Where(a => a.Data >= primeiroDia);
            }
            if (fim is { } ultimaData && ultimaData < DateOnly.MaxValue)
            {
                var depoisDoUltimoDia = ultimaData.AddDays(1).ToDateTime(TimeOnly.MinValue);
                consulta = consulta.Where(a => a.Data < depoisDoUltimoDia);
            }

            var total = await consulta.CountAsync(ct);
            var paginas = Math.Max(1, (int)Math.Ceiling(total / (double)porPagina));
            pagina = Math.Clamp(pagina, 1, paginas);
            var registros = await consulta.OrderByDescending(a => a.Data).ThenByDescending(a => a.Id)
                .Skip((pagina - 1) * porPagina).Take(porPagina).ToListAsync(ct);
            return View(new PainelAuditoria(registros, acoes, entidades, usuario, acao, entidade, inicio, fim, total, pagina, paginas, patrimonio));
        }

        [HttpGet, Authorize(Roles = "Admin")]
        public async Task<IActionResult> Detalhes(int id, CancellationToken ct)
        {
            var item = await _context.Auditorias.AsNoTracking().SingleOrDefaultAsync(a => a.Id == id, ct);
            if (item == null) return NotFound();
            var referencia = System.Text.RegularExpressions.Regex.Match(item.Motivo ?? "",
                @"^(?:Correção (?:do produto na|em lote da) movimentação|Movimentação|Devolução vinculada à saída) #([0-9]+)[.:]",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (int.TryParse(referencia.Groups[1].Value, out var movimentoId) &&
                !string.IsNullOrWhiteSpace(item.Patrimonio))
            {
                var patrimonio = item.Patrimonio.Trim().ToUpperInvariant();
                if (await _context.Movimentacoes.AnyAsync(m => m.Id == movimentoId && m.Patrimonio != null &&
                    m.Patrimonio.Trim().ToUpper() == patrimonio, ct))
                    ViewBag.MovimentacaoRelacionadaId = movimentoId;
            }

            return View(item);
        }

        [Authorize]
        public IActionResult PorProduto(string produto)
        {
            if (string.IsNullOrEmpty(produto))
                return RedirectToAction(nameof(Index));

            var auditorias = _context.Auditorias
                .Where(a => a.Produto == produto && a.Tipo == "Produto")
                .OrderByDescending(a => a.Data)
                .ToList();

            ViewBag.Produto = produto;

            return View(auditorias);
        }

    }
}
