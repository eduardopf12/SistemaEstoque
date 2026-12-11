using Microsoft.AspNetCore.Authentication;
using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Estoque.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace Estoque.Controllers;

public partial class AccountController
{
    private const string RecuperacaoSenhaPurpose = "Estoque.Account.RedefinicaoSenha.v1";

    [HttpGet, AllowAnonymous]
    public IActionResult EsqueciSenha() => View();

    [HttpPost, AllowAnonymous, ValidateAntiForgeryToken, EnableRateLimiting("recuperar-senha")]
    public async Task<IActionResult> EsqueciSenha(string? email, [FromServices] IConfiguration configuracao,
        [FromServices] IDataProtectionProvider chaves, [FromServices] ILogger<AccountController> logger, CancellationToken ct)
    {
        email = email?.Trim();
        if (string.IsNullOrWhiteSpace(email) || email.Length > 254 || !MailAddress.TryCreate(email, out var endereco) ||
            !string.Equals(email, endereco.Address, StringComparison.OrdinalIgnoreCase))
        {
            ModelState.AddModelError("email", "Informe o e-mail cadastrado.");
            return View();
        }

        var host = configuracao["Email:Smtp:Host"];
        var remetente = configuracao["Email:Smtp:From"];
        var url = EnderecoRedefinicao(configuracao);
        if (string.IsNullOrWhiteSpace(host) || !MailAddress.TryCreate(remetente, out var contaEnvio) || url == null)
        {
            ModelState.AddModelError("", "A recuperação por e-mail ainda não está configurada. Entre em contato com o administrador.");
            return View();
        }

        var conta = await _context.Usuarios.AsNoTracking().Where(u => u.Email == email && u.Ativo)
            .Select(u => new { u.Id, u.Senha, u.Email }).FirstOrDefaultAsync(ct);
        if (conta != null && MailAddress.TryCreate(conta.Email, out var destinatario))
        {
            var codigo = new RedefinicaoSenhaToken(conta.Id, ImpressaoSenha(conta.Senha));
            var token = ProtetorRedefinicao(chaves).Protect(JsonSerializer.Serialize(codigo), TimeSpan.FromMinutes(30));
            var link = QueryHelpers.AddQueryString(url.AbsoluteUri, "token", token);
            try
            {
                var tls = configuracao.GetValue("Email:Smtp:StartTls", true);
                using var smtp = new SmtpClient(host, configuracao.GetValue("Email:Smtp:Port", 587)) { EnableSsl = tls };
                var usuarioSmtp = configuracao["Email:Smtp:User"];
                if (!string.IsNullOrWhiteSpace(usuarioSmtp))
                {
                    if (!tls) throw new InvalidOperationException("SMTP autenticado requer STARTTLS.");
                    smtp.Credentials = new NetworkCredential(usuarioSmtp, configuracao["Email:Smtp:Password"]);
                }
                using var mensagem = new MailMessage(contaEnvio, destinatario)
                {
                    Subject = "Redefinição de senha do Estoque",
                    Body = $"Para criar uma nova senha, abra o link abaixo. Ele vale por 30 minutos e pode ser usado uma vez.\n\n{link}\n\nSe você não solicitou a redefinição, ignore esta mensagem."
                };
                using var prazo = CancellationTokenSource.CreateLinkedTokenSource(ct);
                prazo.CancelAfter(TimeSpan.FromSeconds(10));
                await smtp.SendMailAsync(mensagem, prazo.Token);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested &&
                ex is SmtpException or InvalidOperationException or ArgumentException or OperationCanceledException)
            {
                logger.LogWarning("Falha no envio de recuperação de senha ({Tipo}).", ex.GetType().Name);
            }
        }

        TempData["RecuperacaoEnviada"] = "Se o e-mail estiver cadastrado e ativo, você receberá um link para redefinir a senha.";
        return RedirectToAction(nameof(EsqueciSenha));
    }

    [HttpGet, AllowAnonymous, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> RedefinirSenha(string? token, [FromServices] IDataProtectionProvider chaves, CancellationToken ct)
    {
        Response.Headers["Referrer-Policy"] = "no-referrer";
        var codigo = LerRedefinicao(chaves, token);
        if (codigo == null || await ContaRedefinicao(codigo, ct) == null)
            return View("LinkRedefinicaoInvalido");
        return View(new RedefinirSenhaForm { Token = token! });
    }

    [HttpPost, AllowAnonymous, ValidateAntiForgeryToken, EnableRateLimiting("recuperar-senha"),
        ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> RedefinirSenha(RedefinirSenhaForm form, [FromServices] IDataProtectionProvider chaves, CancellationToken ct)
    {
        Response.Headers["Referrer-Policy"] = "no-referrer";
        var codigo = LerRedefinicao(chaves, form.Token);
        var senhaAtual = codigo == null ? null : await ContaRedefinicao(codigo, ct);
        if (senhaAtual == null) return View("LinkRedefinicaoInvalido");

        if (Encoding.UTF8.GetByteCount(form.NovaSenha ?? "") > 72)
            ModelState.AddModelError(nameof(form.NovaSenha), "A senha é longa demais. Reduza o tamanho.");
        if (!ModelState.IsValid) return View(form);

        var novoHash = Utils.HashSenha(form.NovaSenha!);
        var alteradas = await _context.Usuarios.Where(u => u.Id == codigo!.UsuarioId && u.Ativo && u.Senha == senhaAtual)
            .ExecuteUpdateAsync(update => update.SetProperty(u => u.Senha, novoHash)
                .SetProperty(u => u.AlterarSenhaProximoLogin, false), ct);
        if (alteradas != 1) return View("LinkRedefinicaoInvalido");

        await HttpContext.SignOutAsync(Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationDefaults.AuthenticationScheme);
        TempData["Sucesso"] = "Senha redefinida. Entre com a nova senha.";
        return RedirectToAction(nameof(Login));
    }

    private async Task<string?> ContaRedefinicao(RedefinicaoSenhaToken codigo, CancellationToken ct)
    {
        var senha = await _context.Usuarios.AsNoTracking().Where(u => u.Id == codigo.UsuarioId && u.Ativo)
            .Select(u => u.Senha).SingleOrDefaultAsync(ct);
        return senha != null && string.Equals(ImpressaoSenha(senha), codigo.Impressao, StringComparison.Ordinal) ? senha : null;
    }

    private static string ImpressaoSenha(string senha) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(senha)));

    private static ITimeLimitedDataProtector ProtetorRedefinicao(IDataProtectionProvider chaves) =>
        chaves.CreateProtector(RecuperacaoSenhaPurpose).ToTimeLimitedDataProtector();

    private static RedefinicaoSenhaToken? LerRedefinicao(IDataProtectionProvider chaves, string? token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 2048) return null;
        try { return JsonSerializer.Deserialize<RedefinicaoSenhaToken>(ProtetorRedefinicao(chaves).Unprotect(token)); }
        catch (Exception ex) when (ex is CryptographicException or FormatException or JsonException) { return null; }
    }

    private static Uri? EnderecoRedefinicao(IConfiguration configuracao)
    {
        var valor = configuracao["Email:PublicBaseUrl"]?.Trim();
        if (valor == null || !Uri.TryCreate(valor.TrimEnd('/') + "/", UriKind.Absolute, out var raiz) ||
            raiz.Host.Length == 0 || raiz.UserInfo.Length > 0 || raiz.Query.Length > 0 || raiz.Fragment.Length > 0 ||
            (raiz.Scheme != "https" && (raiz.Scheme != "http" || !configuracao.GetValue<bool>("Authentication:AllowHttp"))))
            return null;
        return new Uri(raiz, "Account/RedefinirSenha");
    }

    private sealed record RedefinicaoSenhaToken(int UsuarioId, string Impressao);
}
