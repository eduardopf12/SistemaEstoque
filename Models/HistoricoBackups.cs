namespace Estoque.Models;

public sealed record HistoricoBackups(
    IReadOnlyList<BackupLog> Registros, IReadOnlySet<string> Arquivos, string Busca, string Status,
    int Total, int Pagina, int Paginas);
