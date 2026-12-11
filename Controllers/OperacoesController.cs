using System.Security.Claims;
using Estoque.Data;
using Estoque.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Estoque.Controllers;

[Authorize]
public sealed partial class OperacoesController : Controller
{
    private readonly AppDbContext banco;

    public OperacoesController(AppDbContext banco)
    {
        this.banco = banco;
    }

    private string Responsavel => User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? "Sistema";

    [HttpGet]
    public IActionResult Index() => View();

    [HttpGet]
    public async Task<IActionResult> TermosEquipamentos(string? patrimonio, CancellationToken ct, int pagina = 1)
    {
        var codigos = (patrimonio ?? "").Split([',', ';'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(NormalizarPatrimonio).Distinct().ToArray();
        if (codigos.Length > EstoqueWeb.Controllers.MovimentacoesController.EquipamentosPorTermo ||
            codigos.Any(codigo => codigo.Length == 0))
            return BadRequest("Informe até 7 patrimônios separados por vírgula, com no máximo 120 caracteres cada.");

        var movimentos = banco.Movimentacoes.AsNoTracking().Include(m => m.Produto)
            .Where(m => m.Tipo == "Entrada" || m.Tipo == "Saida" || m.Tipo == "Saída")
            .OrderByDescending(m => m.Data).ThenByDescending(m => m.Id);
        const int porPagina = 30;
        pagina = Math.Clamp(pagina, 1, int.MaxValue / porPagina);
        var inicio = (pagina - 1) * porPagina;
        var encontrados = new List<Movimentacao>();
        var temProxima = false;
        foreach (var codigo in codigos.DefaultIfEmpty(""))
        {
            var consulta = movimentos;
            if (codigo.Length > 0)
            {
                var prefixo = codigo.TrimEnd('X', '*');
                if (!System.Text.RegularExpressions.Regex.IsMatch(prefixo, @"^\d{2}-\d{1,5}$"))
                    prefixo = codigo;

                var compacto = prefixo.Replace("-", "");
                var expandido = prefixo.Length >= 4 && prefixo[2] == '-' &&
                    System.Text.RegularExpressions.Regex.IsMatch(prefixo, @"^\d{2}-\d{1,5}$")
                    ? prefixo[..2] + "0000000" + prefixo[3..] : compacto;

                consulta = movimentos.Where(m => m.Patrimonio != null &&
                    (m.Patrimonio.Trim().ToUpper().StartsWith(prefixo) ||
                     m.Patrimonio.Trim().ToUpper().StartsWith(compacto) ||
                     m.Patrimonio.Trim().ToUpper().StartsWith(expandido)))
                    .OrderByDescending(m => m.Data).ThenByDescending(m => m.Id);
            }

            var resultados = await consulta.Skip(inicio).Take(porPagina + 1).ToListAsync(ct);
            temProxima |= resultados.Count > porPagina;
            encontrados.AddRange(resultados.Take(porPagina));
        }

        ViewBag.Patrimonio = string.Join(", ", codigos);
        ViewBag.Pagina = pagina;
        ViewBag.TemProxima = temProxima;
        return View(encontrados.DistinctBy(m => m.Id).OrderByDescending(m => m.Data).ThenByDescending(m => m.Id).ToList());
    }

    [HttpGet]
    public async Task<IActionResult> RevisarPatrimoniosTermo(string? patrimonios, string? tipo, CancellationToken ct)
    {
        var codigos = (patrimonios ?? "").Split(['\r', '\n', ',', ';', '\t'],
            StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (codigos.Length is < 1 or > 30 || codigos.Any(codigo => codigo.Length > 120) ||
            tipo is not ("Entrada" or "Saida"))
            return BadRequest("Informe de 1 a 30 patrimônios de até 120 caracteres e escolha Entrada ou Saída.");

        var linhas = new List<object>();
        var vistos = new HashSet<string>(StringComparer.Ordinal);
        foreach (var informado in codigos)
        {
            var codigo = NormalizarPatrimonio(informado);
            var variantes = new HashSet<string>(StringComparer.Ordinal) { codigo };
            var compacto = codigo.Replace("-", "");
            if (System.Text.RegularExpressions.Regex.IsMatch(codigo, @"^\d{2}-?\d{4,5}$"))
            {
                var numero = int.Parse(compacto[2..], System.Globalization.CultureInfo.InvariantCulture);
                variantes.Add($"{compacto[..2]}-{numero}");
                variantes.Add($"{compacto[..2]}-{numero:D5}");
                variantes.Add($"{compacto[..2]}{numero}");
                variantes.Add($"{compacto[..2]}{numero:D5}");
                variantes.Add($"{compacto[..2]}0000000{numero:D5}");
            }
            else if (System.Text.RegularExpressions.Regex.IsMatch(codigo, @"^\d{2}0{7}\d{5}$"))
            {
                var numero = int.Parse(codigo[9..], System.Globalization.CultureInfo.InvariantCulture);
                variantes.Add($"{codigo[..2]}-{numero}");
                variantes.Add($"{codigo[..2]}-{numero:D5}");
                variantes.Add($"{codigo[..2]}{numero}");
                variantes.Add($"{codigo[..2]}{numero:D5}");
            }

            // Mantém a mesma chave para o número abreviado e para o formato de 14 dígitos.
            var chave = variantes.OrderByDescending(v => v.Length).ThenBy(v => v, StringComparer.Ordinal).First();
            if (!vistos.Add(chave))
            {
                linhas.Add(new { informado, status = "Repetido na lista." });
                continue;
            }

            var correspondencias = variantes.ToArray();
            var registros = banco.Movimentacoes.AsNoTracking()
                .Where(m => m.Patrimonio != null && correspondencias.Contains(m.Patrimonio.Trim().ToUpper()));
            var mov = await registros
                .Where(m => m.Tipo == tipo || (tipo == "Saida" && m.Tipo == "Saída"))
                .OrderByDescending(m => m.Data).ThenByDescending(m => m.Id)
                .Select(m => new { id = m.Id, nome = m.Produto!.Nome, patrimonio = m.Patrimonio, tipo = m.Tipo,
                    setor = m.Setor, data = m.Data }).FirstOrDefaultAsync(ct);

            if (mov != null)
                linhas.Add(new { informado, item = mov });
            else
                linhas.Add(new { informado, status = await registros.AnyAsync(ct)
                    ? "Sem movimentação do tipo escolhido." : "Patrimônio não encontrado." });
        }

        return Json(linhas);
    }

    [HttpGet]
    public async Task<IActionResult> Inventario(int? produtoId, CancellationToken ct, bool emRevisao = false)
    {
        ViewBag.ProdutoSelecionado = produtoId;
        ViewBag.EmRevisao = emRevisao;
        var consulta = emRevisao ? InventariosEmRevisao() : banco.ConferenciasInventario.AsNoTracking();
        return View(await consulta.OrderByDescending(c => c.Id).Take(100).ToListAsync(ct));
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = PermissoesEstoque.Conferir)]
    public async Task<IActionResult> AbrirConferencia(string? nome, CancellationToken ct)
    {
        nome = nome?.Trim();
        if (string.IsNullOrEmpty(nome) || nome.Length > 120)
            return Voltar(nameof(Inventario), "Informe um nome com até 120 caracteres.");

        var conferencia = new ConferenciaInventario { Nome = nome, AbertaPor = Responsavel, AbertaEm = DateTime.Now };
        banco.ConferenciasInventario.Add(conferencia);
        await banco.SaveChangesAsync(ct);
        return RedirectToAction(nameof(Conferencia), new { id = conferencia.Id });
    }

    [HttpGet]
    public async Task<IActionResult> Conferencia(int id, int? produtoId, CancellationToken ct)
    {
        var conferencia = await banco.ConferenciasInventario.AsNoTracking().Include(c => c.Contagens)
            .SingleOrDefaultAsync(c => c.Id == id, ct);
        if (conferencia == null) return NotFound();

        var produtos = conferencia.Estado == EstadoConferencia.Contagem
            ? await banco.Produtos.AsNoTracking().OrderBy(p => p.Nome)
                .Select(p => new ProdutoParaConferencia(p.Id, p.Nome, p.Estoque)).ToArrayAsync(ct)
            : [];
        ViewBag.ProdutoSelecionado = produtoId;
        return View(new ConferenciaDetalhes(conferencia, produtos));
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = PermissoesEstoque.Conferir)]
    public async Task<IActionResult> Contar(int id, int produtoId, string? setor, int? quantidade, CancellationToken ct)
    {
        setor = setor?.Trim();
        if (!ModelState.IsValid || string.IsNullOrEmpty(setor) || setor.Length > 120 || quantidade is null or < 0)
            return Voltar(nameof(Conferencia), "Informe um setor e uma contagem inteira igual ou maior que zero.", id);

        var conferencia = await banco.ConferenciasInventario.Include(c => c.Contagens).SingleOrDefaultAsync(c => c.Id == id, ct);
        if (conferencia == null) return NotFound();
        if (conferencia.Estado != EstadoConferencia.Contagem)
            return Voltar(nameof(Conferencia), "A conferência não aceita mais contagens.", id);

        var produto = await banco.Produtos.AsNoTracking().SingleOrDefaultAsync(p => p.Id == produtoId, ct);
        if (produto == null) return Voltar(nameof(Conferencia), "Selecione um produto válido.", id);

        AtualizarContagem(conferencia, produto, setor, quantidade.Value);
        conferencia.Versao++;
        return await SalvarRetornando(nameof(Conferencia), "Contagem registrada.", ct, id);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = PermissoesEstoque.Conferir)]
    public async Task<IActionResult> EnviarConferencia(int id, bool completa, CancellationToken ct)
    {
        var conferencia = await banco.ConferenciasInventario.Include(c => c.Contagens).SingleOrDefaultAsync(c => c.Id == id, ct);
        if (conferencia == null) return NotFound();
        if (conferencia.Estado != EstadoConferencia.Contagem || !completa || conferencia.Contagens.Count == 0)
            return Voltar(nameof(Conferencia), "Registre a contagem e confirme a cobertura de todos os setores dos produtos contados.", id);

        if (conferencia.Contagens.GroupBy(c => c.ProdutoId).Any(g => g.Sum(c => (long)c.Quantidade) > int.MaxValue))
            return Voltar(nameof(Conferencia), "A contagem consolidada excede o limite do estoque.", id);

        conferencia.Estado = EstadoConferencia.Revisao;
        conferencia.Versao++;
        return await SalvarRetornando(nameof(Conferencia), "Conferência enviada para revisão.", ct, id);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = PermissoesEstoque.Aprovar)]
    public async Task<IActionResult> DecidirConferencia(int id, bool aprovar, string? motivo, CancellationToken ct)
    {
        motivo = motivo?.Trim();
        if (string.IsNullOrEmpty(motivo) || motivo.Length > 500)
            return Voltar(nameof(Conferencia), "Informe o motivo (até 500 caracteres).", id);

        await using var transacao = await banco.Database.BeginTransactionAsync(ct);
        var conferencia = await banco.ConferenciasInventario.Include(c => c.Contagens).SingleOrDefaultAsync(c => c.Id == id, ct);
        if (conferencia == null) return NotFound();
        if (conferencia.Estado != EstadoConferencia.Revisao && (aprovar || conferencia.Estado != EstadoConferencia.Contagem))
            return Voltar(nameof(Conferencia), "A conferência já foi encerrada ou ainda não foi enviada.", id);

        if (aprovar)
        {
            foreach (var grupo in conferencia.Contagens.GroupBy(c => c.ProdutoId).OrderBy(g => g.Key))
            {
                var primeira = grupo.First();
                var total = checked((int)grupo.Sum(c => (long)c.Quantidade));
                var saldoInicial = primeira.SaldoInicial;
                var produto = banco.Produtos.Where(p => p.Id == grupo.Key && p.Estoque == saldoInicial);
                if (total == saldoInicial)
                {
                    if (!await produto.AnyAsync(ct))
                        return Voltar(nameof(Conferencia), $"O saldo de {primeira.ProdutoNome} mudou. Abra uma nova conferência.", id);
                    continue;
                }

                var alterados = await produto.ExecuteUpdateAsync(set => set
                    .SetProperty(p => p.Estoque, total).SetProperty(p => p.Quantidade, total), ct);
                if (alterados != 1)
                    return Voltar(nameof(Conferencia), $"O saldo de {primeira.ProdutoNome} mudou. Abra uma nova conferência.", id);

                RegistrarAuditoria("AJUSTE_INVENTARIO", primeira.ProdutoNome, (int)Math.Min(int.MaxValue, Math.Abs((long)total - saldoInicial)),
                    $"Conferência {id}: saldo de {saldoInicial} para {total}. {motivo}");
            }
        }

        conferencia.Estado = aprovar ? EstadoConferencia.Aprovada : EstadoConferencia.Cancelada;
        conferencia.DecididaEm = DateTime.Now;
        conferencia.DecididaPor = Responsavel;
        conferencia.Motivo = motivo;
        conferencia.Versao++;
        try
        {
            await banco.SaveChangesAsync(ct);
            await transacao.CommitAsync(ct);
            return Voltar(nameof(Conferencia), aprovar ? "Conferência aprovada." : "Conferência cancelada.", id);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Voltar(nameof(Conferencia), "A conferência foi alterada. Atualize a tela e confira o estado.", id);
        }
    }

    [HttpGet]
    public async Task<IActionResult> Transferencias(string? patrimonio, CancellationToken ct, bool pendentes = false)
    {
        var chave = NormalizarPatrimonio(patrimonio);
        var setor = chave.Length == 0 ? null : (await ConsultarLocal(chave, ct)).Setor;
        ViewBag.SomentePendentes = pendentes;
        var consulta = pendentes ? EnviosPendentes() : banco.TransferenciasPatrimonio.AsNoTracking();
        if (chave.Length > 0) consulta = consulta.Where(t => t.Patrimonio == chave);
        var registros = await consulta.OrderByDescending(t => t.Id).Take(100).ToListAsync(ct);
        return View(new TransferenciasPainel(chave, setor, registros));
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = PermissoesEstoque.Enviar)]
    public async Task<IActionResult> EnviarTransferencia(string? patrimonio, string? destino, CancellationToken ct)
    {
        var chave = NormalizarPatrimonio(patrimonio);
        destino = destino?.Trim();
        if (chave.Length == 0 || string.IsNullOrEmpty(destino) || destino.Length > 120)
            return VoltarTransferencia(chave, "Informe o patrimônio e um destino com até 120 caracteres.");


        var erro = await RegistrarEnvios([chave], destino, ct);
        return VoltarTransferencia(chave, erro ?? "Transferência registrada. Aguarda recebimento.");
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = PermissoesEstoque.Receber)]
    public async Task<IActionResult> EncerrarTransferencia(int id, bool receber, CancellationToken ct)
    {
        if (!receber && !PermissoesEstoque.Pode(User, PermissoesEstoque.Enviar)) return Forbid();
        var envio = await banco.TransferenciasPatrimonio.FindAsync([id], ct);
        if (envio == null) return NotFound();

        var situacao = await ConsultarLocal(envio.Patrimonio, ct);
        var local = situacao.Local;
        if (envio.Estado != EstadoTransferencia.Pendente || local?.TransferenciaPendenteId != id)
            return VoltarTransferencia(envio.Patrimonio, "A transferência já foi encerrada.");
        if (receber && situacao.MovimentoId != envio.MovimentoReferenciaId)
            return VoltarTransferencia(envio.Patrimonio, "Houve uma movimentação posterior. Cancele este envio e confira o setor atual.");

        if (receber) local.Setor = envio.Destino;
        local.TransferenciaPendenteId = null;
        local.Versao++;
        envio.Estado = receber ? EstadoTransferencia.Recebida : EstadoTransferencia.Cancelada;
        envio.EncerradaPor = Responsavel;
        envio.EncerradaEm = DateTime.Now;

        try { await banco.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return VoltarTransferencia(envio.Patrimonio, "O estado mudou. Consulte o histórico."); }
        return VoltarTransferencia(envio.Patrimonio, receber ? "Recebimento confirmado." : "Transferência cancelada.");
    }

    private async Task<(LocalPatrimonio? Local, string? Setor, int MovimentoId)> ConsultarLocal(string chave, CancellationToken ct)
    {
        var local = await banco.LocaisPatrimonio.FindAsync([chave], ct);
        var movimento = await MovimentosDoPatrimonio(chave).AsNoTracking()
            .OrderByDescending(m => m.Data).ThenByDescending(m => m.Id).Select(m => new { m.Id, m.Setor, m.Data }).FirstOrDefaultAsync(ct);
        var id = movimento?.Id ?? 0;
        var setor = local != null && id == local.MovimentoReferenciaId ? local.Setor : movimento?.Setor;
        var devolucao = await banco.EquipamentosTi.AsNoTracking().Where(e => e.Patrimonio == chave && e.DevolvidoEm != null)
            .Select(e => new { e.DevolvidoEm, e.SetorDevolucao }).FirstOrDefaultAsync(ct);
        if (devolucao?.DevolvidoEm is { } data && (movimento == null || data >= movimento.Data))
        {
            var recebidoEm = await banco.TransferenciasPatrimonio.AsNoTracking()
                .Where(t => t.Patrimonio == chave && t.Estado == EstadoTransferencia.Recebida && t.MovimentoReferenciaId == id)
                .MaxAsync(t => t.EncerradaEm, ct);
            if (recebidoEm == null || data >= recebidoEm) setor = devolucao.SetorDevolucao;
        }
        return (local, string.IsNullOrWhiteSpace(setor) ? null : setor.Trim(), id);
    }

    private static string NormalizarPatrimonio(string? patrimonio)
    {
        var texto = patrimonio?.Trim() ?? "";
        return texto.Length <= 120 ? texto.ToUpperInvariant() : "";
    }

    private IActionResult VoltarTransferencia(string patrimonio, string mensagem)
    {
        TempData["Operacao"] = mensagem;
        return RedirectToAction(nameof(Transferencias), new { patrimonio });
    }

    private async Task<IActionResult> SalvarRetornando(string acao, string mensagem, CancellationToken ct, int id)
    {
        try { await banco.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { mensagem = "A conferência mudou. Atualize a tela e tente novamente."; }
        return Voltar(acao, mensagem, id);
    }

    private IActionResult Voltar(string acao, string mensagem, int? id = null)
    {
        TempData["Operacao"] = mensagem;
        return RedirectToAction(acao, new { id });
    }

    private void RegistrarAuditoria(string acao, string produto, int quantidade, string motivo) =>
        banco.Auditorias.Add(new Auditoria
        {
            Usuario = Responsavel, Acao = acao, Produto = produto, Quantidade = quantidade, Tipo = "Produto",
            Entidade = "Produto", Patrimonio = "-", Ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "-",
            Data = DateTime.Now, Motivo = motivo
        });
}
