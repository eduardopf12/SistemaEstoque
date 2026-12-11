namespace Estoque.Models;

public sealed record PainelAuditoria(
    IReadOnlyList<Auditoria> Registros, IReadOnlyList<string> Acoes, IReadOnlyList<string> Entidades,
    string Usuario, string Acao, string Entidade, DateOnly? Inicio, DateOnly? Fim,
    int Total, int Pagina, int Paginas, string Patrimonio);

public sealed record UsuarioLinha(int Id, string Nome, string Email, string Perfil, bool Ativo, DateTime? UltimoLogin);
public sealed record PainelUsuarios(
    IReadOnlyList<UsuarioLinha> Usuarios, IReadOnlyList<string> Perfis, IReadOnlyList<UsuarioLog> Atividade,
    string Busca, string Perfil, string Status, string? EmailAtual, int Total, int Ativos, int Administradores);
