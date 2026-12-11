namespace Estoque.Models;

public static class LocaisSejus
{
    public static IReadOnlyList<GrupoLocalSejus> Grupos { get; } = Array.AsReadOnly(new GrupoLocalSejus[]
    {
        new("Sede", Array.AsReadOnly(new[]
        {
            "SEDE", "NAP_METROPOLITANA", "ARQUIVO", "ASSIIN", "ASSESSI", "AST", "CARTORIO", "COMPRAS",
            "FUNPEN", "GASP", "GEARE", "GEFAP", "GEFIN", "GELIC", "GERAA", "GETRA", "GERED", "SUBED",
            "GGAD", "GA", "GGP", "GS", "GSSP", "GTIC", "IMPRENSA", "NDH", "SASP", "SGA", "STI", "SRES", "UECI"
        })),
        new("Grande Vitória", Array.AsReadOnly(new[]
        {
            "CASCUVV", "CDPG", "CDPS", "CPFC", "GAPM", "PSC 1", "PSC 2", "COPEN", "UGP",
            "CENTRA_ALVARAS", "CORREGEDORIA", "GAJUR", "GELOG", "GRSC", "CECAVI", "PATRIMONIO"
        })),
        new("Norte", Array.AsReadOnly(new[]
        {
            "CDPA", "CDPCOL", "CDPSDN", "CDPSM", "CDRL", "CPFCOL", "NAP_NOROESTE",
            "PRBSF", "PRL", "PRSM", "PSMCOL", "PSMECOL", "PSSM"
        })),
        new("Sul", Array.AsReadOnly(new[] { "CDPCI", "CDPM", "CPFCI", "GTM", "NAP_SUL", "PRCI" })),
        new("Viana", Array.AsReadOnly(new[]
        {
            "CDPV2", "CTV", "GEARE_VIANA", "FARMACIA", "PAES", "PSMA 1", "PSMA 2", "PSME 1", "PSME 2", "USP"
        })),
        new("Xuri", Array.AsReadOnly(new[] { "CDPVV", "PEVV 1", "PEVV 2", "PEVV 3", "PESVV", "PEVV 5", "PEVV 6" }))
    });
}

public sealed record GrupoLocalSejus(string Regiao, IReadOnlyList<string> Locais);
