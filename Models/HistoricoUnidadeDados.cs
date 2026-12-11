namespace Estoque.Models;

public sealed record EventoUnidade(int Id, DateTime Data, string Acao, string? Patrimonio,
    string? Produto, string Local, bool Transferencia);
public sealed record HistoricoUnidadeDados(IReadOnlyList<PatrimonioPorSetor> Atuais,
    IReadOnlyList<EventoUnidade> Eventos, int Pagina, int Paginas, int Total);
