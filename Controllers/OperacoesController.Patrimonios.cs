using Estoque.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Estoque.Controllers;

public sealed partial class OperacoesController
{
    [HttpGet]
    public async Task<IActionResult> Patrimonio(string? patrimonio, [FromServices] IConfiguration configuracao, CancellationToken ct)
    {
        var codigo = NormalizarPatrimonio(patrimonio);
        if (codigo.Length == 0) return NotFound();

        var situacao = await ConsultarLocal(codigo, ct);
        var movimentacoes = await MovimentosDoPatrimonio(codigo).AsNoTracking()
            .OrderByDescending(m => m.Data).ThenByDescending(m => m.Id)
            .Select(m => new { m.Id, m.Tipo, m.Setor, m.Data, m.ProdutoId, Nome = m.Produto!.Nome })
            .Take(100).ToListAsync(ct);

        var ultima = movimentacoes.FirstOrDefault();
        ViewBag.UltimoMovimento = ultima == null ? null : new EventoPatrimonio(ultima.Data,
            ultima.Tipo == "Saida" ? "Saída" : ultima.Tipo, ultima.Setor, null,
            Url.Action("Details", "Movimentacoes", new { id = ultima.Id }));
        var produto = ultima == null
            ? await banco.Produtos.AsNoTracking().Where(p => p.Patrimonio != null && p.Patrimonio.Trim().ToUpper() == codigo)
                .OrderBy(p => p.Id).Select(p => new { p.Id, p.Nome }).FirstOrDefaultAsync(ct)
            : new { Id = ultima.ProdutoId, ultima.Nome };
        var equipamento = await banco.EquipamentosTi.AsNoTracking().SingleOrDefaultAsync(e => e.Patrimonio == codigo, ct);
        if (produto == null && equipamento == null) return NotFound();
        var historicoTecnico = banco.AtendimentosTi.AsNoTracking().Where(a => a.Patrimonio == codigo);
        var atendimentos = await historicoTecnico.OrderByDescending(a => a.RecebidoEm).ThenByDescending(a => a.Id)
            .Take(100).ToListAsync(ct);

        var transferencias = await banco.TransferenciasPatrimonio.AsNoTracking()
            .Where(t => t.Patrimonio == codigo).OrderByDescending(t => t.Id).Take(100).ToListAsync(ct);
        var recebimento = await banco.TransferenciasPatrimonio.AsNoTracking()
            .Where(t => t.Patrimonio == codigo && t.Estado == EstadoTransferencia.Recebida &&
                        t.MovimentoReferenciaId == situacao.MovimentoId && t.Destino == situacao.Setor)
            .OrderByDescending(t => t.Id).Select(t => new { t.EncerradaEm, t.EncerradaPor }).FirstOrDefaultAsync(ct);
        var pendente = situacao.Local?.TransferenciaPendenteId is { } pendenteId
            ? await banco.TransferenciasPatrimonio.AsNoTracking()
                .FirstOrDefaultAsync(t => t.Id == pendenteId && t.Estado == EstadoTransferencia.Pendente, ct)
            : null;

        var eventos = movimentacoes.Select(m => new EventoPatrimonio(m.Data,
            string.Equals(m.Tipo, "Saida", StringComparison.OrdinalIgnoreCase) ? "Saída" : m.Tipo,
            m.Setor, null, Url.Action("Details", "Movimentacoes", new { id = m.Id }))).ToList();

        foreach (var t in transferencias)
        {
            var trajeto = $"{t.Origem} → {t.Destino}";
            var link = t.Estado == EstadoTransferencia.Cancelada
                ? Url.Action(nameof(Transferencias), new { patrimonio = codigo })
                : Url.Action(nameof(TermoTransferencia), new { id = t.Id });
            eventos.Add(new EventoPatrimonio(t.SolicitadaEm, "Transferência enviada", trajeto, t.SolicitadaPor, link));
            if (t.EncerradaEm is { } data)
                eventos.Add(new EventoPatrimonio(data,
                    t.Estado == EstadoTransferencia.Recebida ? "Recebimento confirmado" : "Transferência cancelada",
                    trajeto, t.EncerradaPor, link));
        }

        foreach (var a in atendimentos)
        {
            eventos.Add(new EventoPatrimonio(a.RecebidoEm, $"Recebido na Informática · {a.Tipo} · chamado {a.Chamado}",
                $"{a.UnidadeOrigem} / {a.SetorOrigem} → Informática", a.RecebidoPor));
            if (a.DevolvidoEm is { } data)
                eventos.Add(new EventoPatrimonio(data, $"Devolvido após atendimento · chamado {a.Chamado}",
                    $"{a.UnidadeDestino} / {a.SetorDestino}", a.DevolvidoPor));
        }

        var atualizado = recebimento?.EncerradaEm ?? ultima?.Data;
        var setor = situacao.Setor;
        var confirmadoPor = recebimento?.EncerradaPor;
        string? unidade = null;
        string? fonte = confirmadoPor == null ? null : "Recebimento de transferência";
        if (equipamento?.DevolvidoEm is { } devolucao && (atualizado == null || devolucao >= atualizado))
        {
            setor = equipamento.SetorDevolucao;
            unidade = equipamento.UnidadeDevolucao;
            atualizado = devolucao;
            confirmadoPor = atendimentos.Where(a => a.DevolvidoEm == devolucao).Select(a => a.DevolvidoPor).FirstOrDefault();
            fonte = "Devolução após atendimento";
        }

        var chamadosGarantia = await banco.ChamadosGarantia.AsNoTracking().Where(c => c.Patrimonio == codigo)
            .OrderByDescending(c => c.DataAbertura).ThenByDescending(c => c.Id).Take(50).ToListAsync(ct);
        foreach (var chamado in chamadosGarantia)
        {
            var link = Url.Action(nameof(Garantias), new { busca = chamado.Ticket, situacao = "todos" });
            eventos.Add(new EventoPatrimonio(chamado.DataAbertura.ToDateTime(TimeOnly.MinValue),
                "Chamado de garantia aberto", chamado.Ticket, null, link));
            if (chamado.SolucionadoEm is { } resolvido)
                eventos.Add(new EventoPatrimonio(resolvido, "Chamado de garantia solucionado", chamado.Ticket, null, link));
        }
        return View(new FichaPatrimonio(codigo, equipamento?.Modelo ?? produto!.Nome, produto?.Id, setor,
            atualizado, confirmadoPor, pendente, pendente != null && pendente.MovimentoReferenciaId != situacao.MovimentoId,
            eventos.OrderByDescending(e => e.Data).Take(100).ToArray(),
            chamadosGarantia, unidade, fonte, equipamento?.ChamadoGlpi, LinkDoGlpi(equipamento?.ChamadoGlpi, configuracao)));
    }

    [HttpGet]
    public async Task<IActionResult> PatrimoniosPorSetor(string? setor, int pagina = 1, CancellationToken ct = default, string? unidade = null, string? busca = null, string? situacao = null)
    {
        const int porPagina = 30;
        setor = setor?.Trim() ?? "";
        unidade = unidade?.Trim() ?? "";
        busca = busca?.Trim() ?? "";
        situacao = situacao is "pendente" or "localizado" ? situacao : "";
        if (setor.Length > 120 || unidade.Length > 120 || busca.Length > 120)
            return BadRequest("Use até 120 caracteres em cada filtro.");

        var atualizados = await ConsultarLocalizacoes(ct);
        var comparador = StringComparer.OrdinalIgnoreCase;
        var setores = atualizados.Values.Select(x => x.Setor).Distinct(comparador).OrderBy(x => x).ToArray();
        var unidades = atualizados.Values.SelectMany(x => new[] { x.Unidade ?? x.Setor, x.DestinoPendente })
            .OfType<string>().Distinct(comparador).OrderBy(x => x).ToArray();
        var correspondentes = atualizados.Values.Where(x =>
            (setor.Length == 0 || comparador.Equals(x.Setor, setor)) &&
            (unidade.Length == 0 || comparador.Equals(x.Unidade ?? x.Setor, unidade) || comparador.Equals(x.DestinoPendente, unidade)) &&
            (busca.Length == 0 || x.Codigo.Contains(busca, StringComparison.OrdinalIgnoreCase) ||
                x.Produto.Contains(busca, StringComparison.OrdinalIgnoreCase))).ToArray();
        var aguardando = correspondentes.Count(x => x.DestinoPendente != null);
        var filtrados = situacao switch
        {
            "pendente" => correspondentes.Where(x => x.DestinoPendente != null).ToArray(),
            "localizado" => correspondentes.Where(x => x.DestinoPendente == null).ToArray(),
            _ => correspondentes
        };
        var paginas = Math.Max(1, (int)Math.Ceiling(filtrados.Length / (double)porPagina));
        pagina = Math.Clamp(pagina, 1, paginas);
        var itens = filtrados.OrderBy(x => x.Setor).ThenBy(x => x.Unidade).ThenBy(x => x.Codigo)
            .Skip((pagina - 1) * porPagina).Take(porPagina).ToArray();
        return View(new ConsultaPatrimonios(setor, setores, itens, pagina, paginas, unidade, unidades,
            busca, situacao, filtrados.Length, aguardando));
    }


    [HttpGet]
    public async Task<IActionResult> DistribuicaoProduto(int produtoId, CancellationToken ct)
    {
        var nome = await banco.Produtos.AsNoTracking().Where(p => p.Id == produtoId)
            .Select(p => p.Nome).SingleOrDefaultAsync(ct);
        if (nome == null) return NotFound();

        ViewBag.ProdutoId = produtoId;
        ViewBag.ProdutoNome = nome;
        var localizacoes = await ConsultarLocalizacoes(ct, produtoId);
        return View(localizacoes.Values.OrderBy(p => p.Codigo).ToArray());
    }

    private async Task<Dictionary<string, PatrimonioPorSetor>> ConsultarLocalizacoes(CancellationToken ct, int? produtoId = null)
    {
        var movimentos = banco.Movimentacoes.AsNoTracking()
            .Where(m => m.Patrimonio != null && m.Patrimonio.Trim() != "");
        var ultimos = movimentos.Where(m => !movimentos.Any(outro =>
            outro.Patrimonio.Trim().ToUpper() == m.Patrimonio.Trim().ToUpper() &&
            (outro.Data > m.Data || (outro.Data == m.Data && outro.Id > m.Id))));

        if (produtoId.HasValue)
            ultimos = ultimos.Where(m => m.ProdutoId == produtoId.Value);

        var mysql = banco.Database.IsMySql();
        var localizacoes = await (from mov in ultimos
                                  let codigo = mov.Patrimonio.Trim().ToUpper()
                                  join local in banco.LocaisPatrimonio.AsNoTracking() on codigo equals
                                      (mysql ? EF.Functions.Collate(local.Patrimonio, "utf8mb4_unicode_ci") : local.Patrimonio) into locais
                                  from local in locais.DefaultIfEmpty()
                                  let atual = local != null && local.MovimentoReferenciaId == mov.Id ? local.Setor : mov.Setor
                                  select new { Codigo = codigo, Produto = mov.Produto!.Nome, Setor = atual, mov.Data, mov.Id, mov.Tipo })
            .ToListAsync(ct);

        var tecnicos = await banco.EquipamentosTi.AsNoTracking()
            .Where(e => e.DevolvidoEm != null)
            .Select(e => new
            {
                e.Patrimonio, e.Modelo, e.DevolvidoEm, e.UnidadeDevolucao, e.SetorDevolucao
            }).ToListAsync(ct);

        var recebimentos = await banco.TransferenciasPatrimonio.AsNoTracking()
            .Where(t => t.Estado == EstadoTransferencia.Recebida && t.EncerradaEm != null)
            .GroupBy(t => new { t.Patrimonio, t.MovimentoReferenciaId })
            .Select(g => new { g.Key.Patrimonio, g.Key.MovimentoReferenciaId, Data = g.Max(t => t.EncerradaEm) })
            .ToListAsync(ct);
        var datasRecebimento = recebimentos.ToDictionary(t => (t.Patrimonio, t.MovimentoReferenciaId), t => t.Data);
        var movimentosPorCodigo = localizacoes.ToDictionary(m => m.Codigo, StringComparer.Ordinal);
        var atualizados = localizacoes.Where(m => !string.IsNullOrWhiteSpace(m.Setor))
            .ToDictionary(m => m.Codigo, m => new PatrimonioPorSetor(m.Codigo, m.Produto, m.Setor!.Trim(), null, m.Data, m.Tipo),
                StringComparer.Ordinal);

        foreach (var equipamento in tecnicos)
        {
            var codigo = equipamento.Patrimonio;

            movimentosPorCodigo.TryGetValue(codigo, out var movimento);
            if (produtoId.HasValue && movimento == null) continue;
            var recebidoEm = datasRecebimento.GetValueOrDefault((codigo, movimento?.Id ?? 0));
            if (equipamento.DevolvidoEm is { } devolvido && (movimento == null || devolvido >= movimento.Data) &&
                (recebidoEm == null || devolvido >= recebidoEm) && !string.IsNullOrWhiteSpace(equipamento.SetorDevolucao))
                atualizados[codigo] = new PatrimonioPorSetor(codigo, equipamento.Modelo,
                    equipamento.SetorDevolucao.Trim(), equipamento.UnidadeDevolucao, movimento?.Data, movimento?.Tipo);
        }

        var envios = await (from local in banco.LocaisPatrimonio.AsNoTracking()
                            join envio in banco.TransferenciasPatrimonio.AsNoTracking()
                                on local.TransferenciaPendenteId equals (int?)envio.Id
                            where envio.Estado == EstadoTransferencia.Pendente
                            select new { local.Patrimonio, envio.Origem, envio.Destino, envio.MovimentoReferenciaId })
            .ToListAsync(ct);
        foreach (var envio in envios)
        {
            movimentosPorCodigo.TryGetValue(envio.Patrimonio, out var movimento);
            if (produtoId.HasValue && movimento == null) continue;
            if (!atualizados.TryGetValue(envio.Patrimonio, out var item))
                item = new PatrimonioPorSetor(envio.Patrimonio, movimento?.Produto ?? "Equipamento não informado",
                    envio.Origem, null, movimento?.Data, movimento?.Tipo);
            atualizados[envio.Patrimonio] = item with
            {
                DestinoPendente = envio.Destino,
                PendenciaDesatualizada = (movimento?.Id ?? 0) != envio.MovimentoReferenciaId
            };
        }

        return atualizados;
    }

    private IQueryable<Movimentacao> MovimentosDoPatrimonio(string codigo) =>
        banco.Movimentacoes.Where(m => m.Patrimonio != null && m.Patrimonio.Trim().ToUpper() == codigo);
}
