namespace Estoque.Models;

public sealed record DadosProdutoImportacao(string Nome, string? Descricao, int Minimo, string? Patrimonio);
public sealed record LinhaProdutoImportacao(int Linha, int? Id, DadosProdutoImportacao Dados, DadosProdutoImportacao? Anterior);
public sealed record PreviaImportacao(Guid Token, string Usuario, IReadOnlyList<LinhaProdutoImportacao> Linhas, IReadOnlyList<string> Erros)
{
    private int aplicando;
    public bool IniciarAplicacao() => Interlocked.Exchange(ref aplicando, 1) == 0;
    public void LiberarAplicacao() => Interlocked.Exchange(ref aplicando, 0);
}
