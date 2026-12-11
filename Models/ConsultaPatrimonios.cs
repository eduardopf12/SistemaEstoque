namespace Estoque.Models;

public sealed record EventoPatrimonio(DateTime Data, string Acao, string Local, string? Responsavel, string? Url = null);
public sealed record FichaPatrimonio(
    string Codigo, string Produto, int? ProdutoId, string? SetorAtual, DateTime? AtualizadoEm,
    string? ConfirmadoPor, TransferenciaPatrimonio? Pendente, bool PendenciaDesatualizada,
    IReadOnlyList<EventoPatrimonio> Eventos,
    IReadOnlyList<ChamadoGarantia> ChamadosGarantia,
    string? UnidadeAtual, string? FonteLocalizacao, string? ChamadoGlpi, string? LinkGlpi);
public sealed record PatrimonioPorSetor(string Codigo, string Produto, string Setor, string? Unidade,
    DateTime? UltimaMovimentacao, string? TipoMovimentacao, string? DestinoPendente = null, bool PendenciaDesatualizada = false);
public sealed record ConsultaPatrimonios(
    string Setor, IReadOnlyList<string> Setores, IReadOnlyList<PatrimonioPorSetor> Itens, int Pagina, int TotalPaginas, string Unidade, IReadOnlyList<string> Unidades,
    string Busca, string Situacao, int Total, int Aguardando);


public sealed record DivergenciasConferenciaQr(int ConferenciaId, string Local, int Esperados, int Encontrados,
    IReadOnlyList<PatrimonioPorSetor> Ausentes, IReadOnlyList<PatrimonioPorSetor> ForaDoLocal, IReadOnlyList<string> SemLocalizacao);
