using Estoque.Data;
using Estoque.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;

namespace EstoqueWeb.Controllers
{
    [Authorize]
    public class DashboardController : Controller
    {
        private readonly AppDbContext _context;

        public DashboardController(AppDbContext context)
        {
            _context = context;
        }

        public IActionResult Index()
        {
            // ===============================
            // 👤 USUÁRIO LOGADO
            // ===============================
            var emailUsuario = User.FindFirstValue(ClaimTypes.Email);

            var usuario = _context.Usuarios
                .FirstOrDefault(u => u.Email == emailUsuario);

            DateTime? ultimoLoginAnterior = usuario?.UltimoLogin;
            ViewBag.UltimoLogin = ultimoLoginAnterior;

            // ===============================
            // 🔔 ATUALIZAÇÕES
            // ===============================
            var atualizacoes = _context.AtualizacoesSistema
                .OrderByDescending(a => a.Data)
                .Take(5)
                .ToList();

            ViewBag.Atualizacoes = atualizacoes;

            int contadorNovidades = 0;
            if (ultimoLoginAnterior.HasValue)
            {
                contadorNovidades = atualizacoes
                    .Count(a => a.Data > ultimoLoginAnterior.Value);
            }

            ViewBag.ContadorNovidades = contadorNovidades;

            // ===============================
            // 📅 DATAS
            // ===============================
            var hoje = DateTime.Today;
            var amanha = hoje.AddDays(1);

            // ===============================
            // 📊 INDICADORES
            // ===============================
            ViewBag.TotalProdutos = _context.Produtos.Count();

            // 👉 TOTAL DE ITENS DISPONÍVEIS NO ESTOQUE
            ViewBag.TotalEstoque = _context.Produtos.Sum(p => (int?)p.Estoque) ?? 0;


            ViewBag.EntradasHoje = _context.Movimentacoes
                .Where(m => m.Tipo.ToLower() == "entrada"
                         && m.Data >= hoje
                         && m.Data < amanha)
                .Sum(m => (int?)m.Quantidade) ?? 0;

            ViewBag.SaidasHoje = _context.Movimentacoes
                .Where(m => m.Tipo.ToLower() == "saida"
                         && m.Data >= hoje
                         && m.Data < amanha)
                .Sum(m => (int?)m.Quantidade) ?? 0;

            // ===============================
            // 🕒 ÚLTIMAS MOVIMENTAÇÕES
            // ===============================
            var inicioSemana = hoje.AddDays(-6);
            var totaisDiarios = _context.Movimentacoes.AsNoTracking()
                .Where(m => m.Data >= inicioSemana && m.Data < amanha)
                .GroupBy(m => m.Data.Date)
                .Select(dia => new
                {
                    Data = dia.Key,
                    Entradas = dia.Sum(m => m.Tipo.ToLower() == "entrada" ? (long)m.Quantidade : 0L),
                    Saidas = dia.Sum(m => m.Tipo.ToLower() == "saida" ? (long)m.Quantidade : 0L)
                })
                .ToDictionary(dia => dia.Data);

            ViewBag.AtividadeSemanal = Enumerable.Range(0, 7).Select(offset =>
            {
                var data = inicioSemana.AddDays(offset);
                totaisDiarios.TryGetValue(data, out var totais);
                return new ResumoMovimentacoesDia(data, totais?.Entradas ?? 0, totais?.Saidas ?? 0);
            }).ToArray();

            ViewBag.UltimasMovimentacoes = _context.Movimentacoes
                .Include(m => m.Produto)
                .OrderByDescending(m => m.Data)
                .Take(5)
                .ToList();

            // ===============================
            // ⚠️ ESTOQUE BAIXO
            // ===============================
            var produtosBaixoEstoque = _context.Produtos.AsNoTracking()
                .Where(p => p.Estoque <= p.EstoqueMinimo);

            ViewBag.TotalBaixoEstoque = produtosBaixoEstoque.Count();
            ViewBag.TransferenciasPendentes = PermissoesEstoque.Pode(User, PermissoesEstoque.Receber)
                ? _context.TransferenciasPatrimonio.Count(t => t.Estado == EstadoTransferencia.Pendente)
                : 0;
            ViewBag.RevisoesPendentes = PermissoesEstoque.Pode(User, PermissoesEstoque.Aprovar)
                ? _context.ConferenciasInventario.Count(c => c.Estado == EstadoConferencia.Revisao)
                : 0;

            ViewBag.GarantiasTi = _context.ChamadosGarantia.Count(c => c.SolucionadoEm == null);
            return View();
        }
    }
}
