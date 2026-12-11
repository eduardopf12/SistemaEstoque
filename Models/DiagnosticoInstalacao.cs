namespace Estoque.Models;

public sealed record DiagnosticoInstalacao(string Banco, string Ambiente, bool Conectou,
    bool ConsultouHistorico, IReadOnlyList<string> MigracoesPendentes, string ExecutavelPdf,
    bool ArquivoPdf, bool HabilitadoPdf);

public sealed record RevisaoAcessosDados(IReadOnlyList<UsuarioLinha> Usuarios, IReadOnlyList<string> Perfis,
    string Busca, string Perfil, string Situacao, int Total, int Pagina, int Paginas);
