using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;

namespace Estoque.Models;

public static class PermissoesEstoque
{
    public const string Movimentar = "MovimentarEstoque";
    public const string Conferir = "ConferirInventario";
    public const string Aprovar = "AprovarInventario";
    public const string Enviar = "EnviarTransferencia";
    public const string Receber = "ReceberTransferencia";
    public const string Estornar = "EstornarMovimentacao";
    private static readonly IReadOnlyDictionary<string, string[]> Regras = new Dictionary<string, string[]>
    {
        [Movimentar] = ["Admin", "Gerente", "Operador", "Usuario"],
        [Conferir] = ["Admin", "Gerente", "Operador", "Usuario", "Conferente"],
        [Aprovar] = ["Admin", "Gerente"],
        [Enviar] = ["Admin", "Gerente"],
        [Receber] = ["Admin", "Gerente", "Recebedor"],
        [Estornar] = ["Admin", "Gerente"]
    };

    private static readonly IReadOnlyDictionary<string, string> Rotulos = new Dictionary<string, string>
    {
        [Movimentar] = "Cadastrar produtos e registrar movimentações",
        [Conferir] = "Registrar contagens de inventário",
        [Aprovar] = "Aprovar ajustes de inventário",
        [Enviar] = "Enviar e cancelar transferências",
        [Receber] = "Confirmar recebimentos",
        [Estornar] = "Estornar movimentações"
    };

    public static string[] AcessosDoPerfil(string? perfil)
    {
        if (string.IsNullOrWhiteSpace(perfil)) return [];
        var acessos = new List<string> { "Consultar estoque e operações" };
        acessos.AddRange(Regras.Where(regra => regra.Value.Contains(perfil)).Select(regra => Rotulos[regra.Key]));
        if (perfil == "Admin") acessos.Add("Gerenciar usuários, auditoria e backups");
        return acessos.ToArray();
    }

    public static bool PerfilValido(string? perfil) => perfil is "Admin" or "Gerente" or "Operador" or "Usuario" or "Conferente" or "Recebedor" or "Visualizador";


    public static bool Pode(ClaimsPrincipal usuario, string regra) => Regras[regra].Any(usuario.IsInRole);
    public static void Configurar(AuthorizationOptions opcoes)
    {
        foreach (var regra in Regras)
            opcoes.AddPolicy(regra.Key, policy => policy.RequireRole(regra.Value));
    }
}

public sealed class LoteMovimentacao
{
    public int Id { get; set; }
    [System.ComponentModel.DataAnnotations.MaxLength(256)] public string Responsavel { get; set; } = "";
    public DateTime Data { get; set; }
    public List<Movimentacao> Movimentacoes { get; set; } = [];
}

public sealed class EstornoMovimentacao
{
    [System.ComponentModel.DataAnnotations.Key] public int MovimentacaoOriginalId { get; set; }
    public int MovimentacaoCompensatoriaId { get; set; }
    [System.ComponentModel.DataAnnotations.MaxLength(500)] public string Motivo { get; set; } = "";
    [System.ComponentModel.DataAnnotations.MaxLength(256)] public string Responsavel { get; set; } = "";
    public DateTime Data { get; set; }
}

public sealed class ItemMovimentacaoLote
{
    public int ProdutoId { get; set; }
    public int Quantidade { get; set; } = 1;
    public string? Patrimonio { get; set; }
}

public sealed class FormularioMovimentacaoLote
{
    public bool EmitirTermo { get; set; }
    public string Tipo { get; set; } = "Saida";
    public string? Setor { get; set; }
    public List<ItemMovimentacaoLote> Itens { get; set; } = [new()];
}

public sealed record ProdutoSaldo(int Id, string Nome, int Estoque);
public sealed record DetalhesMovimentacao(Movimentacao Movimento, EstornoMovimentacao? Estorno, string? SetorAnterior, string? SetorSeguinte);
public sealed record PendenciasEstoque(
    int Transferencias, int Conferencias, int Reposicoes,
    int RecebimentosAtrasados, int PrazoRecebimentoHoras, DateTime LimiteDeAtraso, ResumoNotificacoesPendencias Notificacoes,
    IReadOnlyList<TransferenciaPatrimonio> Envios, IReadOnlyList<ConferenciaInventario> Revisoes, IReadOnlyList<Produto> EstoqueBaixo, int PrazoGarantiaDias);



public sealed record ResumoNotificacoesPendencias(int Aprovacoes, int RecebimentosAtrasados, int GarantiasAtrasadas)
{
    public int Total => Aprovacoes + RecebimentosAtrasados + GarantiasAtrasadas;
}


public sealed record PreviaSaldoLote(string Produto, long Quantidade, int SaldoAtual, long SaldoPrevisto);
