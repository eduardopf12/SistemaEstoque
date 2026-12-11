namespace Estoque.Models;

public sealed class AlteracoesAuditoria
{
    public const string Marcador = "Alterações:";
    private readonly List<string> itens = [];

    public void Comparar<T>(string campo, T antes, T depois)
    {
        if (EqualityComparer<T>.Default.Equals(antes, depois)) return;
        itens.Add($"{campo}: {Exibir(antes)} → {Exibir(depois)}");
    }

    private static string Exibir<T>(T valor)
    {
        var texto = valor?.ToString()?.Replace('\n', ' ').Replace('\r', ' ').Trim();
        return string.IsNullOrWhiteSpace(texto) ? "—" : texto;
    }

    public string? Formatar() => itens.Count == 0 ? null : Marcador + "\n" + string.Join("\n", itens);
}
