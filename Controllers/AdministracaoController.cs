using Estoque.Data;
using Estoque.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Estoque.Controllers;

[Authorize(Roles = "Admin")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AdministracaoController(AppDbContext banco, IWebHostEnvironment ambiente,
    ILogger<AdministracaoController> logger) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Diagnostico(CancellationToken ct)
    {
        var nomeBanco = banco.Database.GetDbConnection().Database;
        var conectou = false;
        var consultouHistorico = false;
        IReadOnlyList<string> pendentes = [];
        try
        {
            conectou = await banco.Database.CanConnectAsync(ct);
            if (conectou)
            {
                pendentes = (await banco.Database.GetPendingMigrationsAsync(ct)).ToArray();
                consultouHistorico = true;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Falha no diagnóstico do banco ({Tipo}).", ex.GetType().Name);
        }

        var executavel = OperatingSystem.IsWindows() ? "wkhtmltopdf.exe" : "wkhtmltopdf";
        var webRoot = ambiente.WebRootPath ?? Path.Combine(ambiente.ContentRootPath, "wwwroot");
        var caminhoPdf = Path.Combine(webRoot, "Rotativa", executavel);
        var arquivoPdf = System.IO.File.Exists(caminhoPdf);
        var habilitado = arquivoPdf && (OperatingSystem.IsWindows() || TemPermissaoDeExecucao(caminhoPdf));
        return View(new DiagnosticoInstalacao(nomeBanco, ambiente.EnvironmentName, conectou,
            consultouHistorico, pendentes, executavel, arquivoPdf, habilitado));
    }

    private static bool TemPermissaoDeExecucao(string caminho)
    {
        if (OperatingSystem.IsWindows()) return true;
        try
        {
            const UnixFileMode modos = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
            return (System.IO.File.GetUnixFileMode(caminho) & modos) != 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    [HttpGet]
    public async Task<IActionResult> RevisaoAcessos(string? busca, string? perfil, string? situacao,
        int pagina = 1, CancellationToken ct = default)
    {
        busca = busca?.Trim() ?? "";
        perfil = perfil?.Trim() ?? "";
        situacao = situacao is "ativos" or "inativos" ? situacao : "";
        if (busca.Length > 160 || perfil.Length > 80) return BadRequest("Revise os filtros.");

        var baseUsuarios = banco.Usuarios.AsNoTracking();
        var perfis = await baseUsuarios.Select(u => u.Perfil).Where(p => p != null && p != "")
            .Distinct().OrderBy(p => p).ToListAsync(ct);
        var consulta = baseUsuarios;
        if (busca.Length > 0) consulta = consulta.Where(u => u.Nome.Contains(busca) || u.Email.Contains(busca) ||
            (u.NomeUsuario != null && u.NomeUsuario.Contains(busca)));
        if (perfil.Length > 0) consulta = consulta.Where(u => u.Perfil == perfil);
        if (situacao.Length > 0) consulta = consulta.Where(u => u.Ativo == (situacao == "ativos"));

        const int tamanho = 25;
        var total = await consulta.CountAsync(ct);
        var paginas = Math.Max(1, (int)Math.Ceiling(total / (double)tamanho));
        pagina = Math.Clamp(pagina, 1, paginas);
        var usuarios = await consulta.OrderBy(u => u.Nome).ThenBy(u => u.Id)
            .Skip((pagina - 1) * tamanho).Take(tamanho)
            .Select(u => new UsuarioLinha(u.Id, u.Nome, u.Email, u.Perfil, u.Ativo, u.UltimoLogin)).ToListAsync(ct);
        return View(new RevisaoAcessosDados(usuarios, perfis, busca, perfil, situacao, total, pagina, paginas));
    }
}
