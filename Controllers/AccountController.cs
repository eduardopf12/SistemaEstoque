using Estoque.Data;
using Estoque.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;

namespace Estoque.Controllers
{
    public partial class AccountController : Controller
    {
        private const string TrocaSenhaUsuario = "TrocaSenha.Usuario";
        private const string TrocaSenhaHash = "TrocaSenha.Hash";
        private const string TrocaSenhaExpiracao = "TrocaSenha.Expiracao";
        private readonly AppDbContext _context;
        [HttpGet, Authorize(Roles = "Admin")]
        public async Task<IActionResult> Index(string? busca, string? perfil, string? status, CancellationToken ct)
        {
            busca = busca?.Trim() ?? "";
            perfil = perfil?.Trim() ?? "";
            status = status is "ativos" or "inativos" ? status : "";
            var usuarios = await _context.Usuarios.AsNoTracking().OrderBy(u => u.Nome).ThenBy(u => u.Id)
                .Select(u => new UsuarioLinha(u.Id, u.Nome, u.Email, u.Perfil, u.Ativo, u.UltimoLogin)).ToListAsync(ct);
            var filtrados = usuarios.Where(u =>
                (busca.Length == 0 || u.Nome.Contains(busca, StringComparison.OrdinalIgnoreCase) || u.Email.Contains(busca, StringComparison.OrdinalIgnoreCase)) &&
                (perfil.Length == 0 || string.Equals(u.Perfil, perfil, StringComparison.OrdinalIgnoreCase)) &&
                (status.Length == 0 || u.Ativo == (status == "ativos"))).ToArray();
            var perfis = usuarios.Select(u => u.Perfil).Where(p => !string.IsNullOrWhiteSpace(p))
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(p => p).ToArray();
            var atividade = await _context.UsuarioLogs.AsNoTracking().OrderByDescending(l => l.Data)
                .ThenByDescending(l => l.Id).Take(5).ToListAsync(ct);
            return View(new PainelUsuarios(filtrados, perfis, atividade, busca, perfil, status,
                User.FindFirstValue(ClaimTypes.Email), usuarios.Count, usuarios.Count(u => u.Ativo),
                usuarios.Count(u => u.Ativo && u.Perfil == "Admin")));
        }

        private bool ContaAtual(Usuario usuario) =>
            string.Equals(User.FindFirstValue(ClaimTypes.Email), usuario.Email, StringComparison.OrdinalIgnoreCase);

        public AccountController(AppDbContext context)
        {
            _context = context;
        }
        [Authorize(Roles = "Admin")]
        public IActionResult Edit(int id)
        {
            var usuario = _context.Usuarios.FirstOrDefault(u => u.Id == id);
            if (usuario == null)
                return NotFound();

            ViewBag.PerfilOriginal = usuario.Perfil;
            var vm = new UsuarioEditViewModel
            {
                Id = usuario.Id,
                Nome = usuario.Nome,
                Email = usuario.Email,
                NomeUsuario = usuario.NomeUsuario,
                AlterarSenhaProximoLogin = usuario.AlterarSenhaProximoLogin,
                Perfil = usuario.Perfil
            };

            return View(vm);
        }


        [HttpPost]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public IActionResult Edit(UsuarioEditViewModel vm)
        {
            if (!PermissoesEstoque.PerfilValido(vm.Perfil))
                ModelState.AddModelError("Perfil", "Selecione um perfil de acesso válido.");

            var usuarioDb = _context.Usuarios.FirstOrDefault(u => u.Id == vm.Id);
            if (usuarioDb == null)
                return NotFound();

            ViewBag.PerfilOriginal = usuarioDb.Perfil;
            vm.NomeUsuario = ValidarNomeUsuario(vm.NomeUsuario, vm.Id);
            if (!ModelState.IsValid) return View(vm);

            if (usuarioDb.Perfil == "Admin" && vm.Perfil != "Admin" &&
                (ContaAtual(usuarioDb) || (usuarioDb.Ativo && _context.Usuarios.Count(u => u.Ativo && u.Perfil == "Admin") <= 1)))
            {
                ModelState.AddModelError(nameof(vm.Perfil), "Mantenha pelo menos um administrador ativo e preserve o perfil da conta atual.");
                return View(vm);
            }

            var alteracoes = new AlteracoesAuditoria();
            alteracoes.Comparar("Nome", usuarioDb.Nome, vm.Nome);
            alteracoes.Comparar("E-mail", usuarioDb.Email, vm.Email);
            alteracoes.Comparar("Nome de usuário", usuarioDb.NomeUsuario, vm.NomeUsuario);
            alteracoes.Comparar("Perfil", usuarioDb.Perfil, vm.Perfil);
            alteracoes.Comparar("Troca de senha no próximo acesso",
                usuarioDb.AlterarSenhaProximoLogin ? "Sim" : "Não", vm.AlterarSenhaProximoLogin ? "Sim" : "Não");
            if (!string.IsNullOrWhiteSpace(vm.Senha))
                alteracoes.Comparar("Senha administrativa", "Senha anterior", "Senha redefinida");

            usuarioDb.Nome = vm.Nome;
            usuarioDb.Email = vm.Email;
            usuarioDb.NomeUsuario = vm.NomeUsuario;
            usuarioDb.Perfil = vm.Perfil;

            // 🔑 só altera senha se preenchida
            if (!string.IsNullOrWhiteSpace(vm.Senha))
                usuarioDb.Senha = Utils.HashSenha(vm.Senha);

            // ✅ Forçar alteração de senha no próximo login
            usuarioDb.AlterarSenhaProximoLogin = vm.AlterarSenhaProximoLogin;

            if (alteracoes.Formatar() is { } resumo)
            {
                _context.Auditorias.Add(new Auditoria
                {
                    Usuario = User.Identity?.Name ?? "Administrador",
                    Acao = "EDIT",
                    Entidade = "Usuário",
                    Tipo = "Usuário",
                    Produto = usuarioDb.Nome,
                    Patrimonio = "-",
                    Ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "-",
                    Data = DateTime.Now,
                    Motivo = resumo
                });
            }

            _context.UsuarioLogs.Add(new UsuarioLog
            {
                Usuario = User.Identity.Name,
                Acao = "Editou",
                Alvo = usuarioDb.Nome,
                Data = DateTime.Now
            });
            if (!SalvarNomeUsuario()) return View(vm);

            TempData["Sucesso"] = "Usuário atualizado com sucesso!";
            return RedirectToAction("Index");
        }




        [HttpPost, ActionName("Delete")]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public IActionResult DeleteConfirmado(int id)
        {
            var usuario = _context.Usuarios.FirstOrDefault(u => u.Id == id);
            if (usuario == null)
                return NotFound();

            if (ContaAtual(usuario))
            {
                TempData["Erro"] = "Você não pode excluir a própria conta.";
                return RedirectToAction(nameof(Index));
            }

            if (usuario.Perfil == "Admin" && usuario.Ativo &&
                _context.Usuarios.Count(u => u.Ativo && u.Perfil == "Admin") <= 1)
            {
                TempData["Erro"] = "Não é possível excluir o último administrador.";
                return RedirectToAction("Index");
            }

            _context.Usuarios.Remove(usuario);

            _context.UsuarioLogs.Add(new UsuarioLog
            {
                Usuario = User.Identity.Name,
                Acao = "Excluiu",
                Alvo = usuario.Nome,
                Data = DateTime.Now
            });

            _context.SaveChanges();

            TempData["Sucesso"] = "Usuário excluído com sucesso!";
            return RedirectToAction("Index");
        }
        [HttpPost, Authorize(Roles = "Admin"), ValidateAntiForgeryToken]
        public IActionResult ToggleStatus(int id)
        {
            var usuario = _context.Usuarios.FirstOrDefault(u => u.Id == id);
            if (usuario == null)
                return NotFound();

            if (ContaAtual(usuario))
            {
                TempData["Erro"] = "Você não pode desativar a própria conta.";
                return RedirectToAction(nameof(Index));
            }

            // Proteção: não desativar último Admin
            if (usuario.Perfil == "Admin" && usuario.Ativo &&
                _context.Usuarios.Count(u => u.Perfil == "Admin" && u.Ativo) <= 1)
            {
                TempData["Erro"] = "Não é possível desativar o último administrador.";
                return RedirectToAction("Index");
            }

            usuario.Ativo = !usuario.Ativo;

            _context.UsuarioLogs.Add(new UsuarioLog
            {
                Usuario = User.Identity.Name,
                Acao = usuario.Ativo ? "Ativou" : "Desativou",
                Alvo = usuario.Nome,
                Data = DateTime.Now
            });

            _context.SaveChanges();

            TempData["Sucesso"] = usuario.Ativo
                ? "Usuário ativado!"
                : "Usuário desativado!";

            return RedirectToAction("Index");
        }


        // LOGIN (GET)
        [AllowAnonymous]
        public IActionResult Login()
        {
            if (User.Identity != null && User.Identity.IsAuthenticated)
                return RedirectToAction("Index", "Dashboard");
            TempData.Remove(TrocaSenhaUsuario);
            TempData.Remove(TrocaSenhaHash);
            TempData.Remove(TrocaSenhaExpiracao);
            return View();
        }

        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(string email, string senha)
        {
            email = email?.Trim() ?? "";
            ViewData["EmailInformado"] = email;
            if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(senha))
            {
                ViewBag.Erro = "Informe o e-mail ou nome de usuário e a senha.";
                return View();
            }

            // 🔑 Procura usuário pelo email
            var user = await _context.Usuarios.FirstOrDefaultAsync(u => u.Email == email);
            if (user == null && !email.Contains('@'))
            {
                var nomeUsuario = email.ToLowerInvariant();
                user = await _context.Usuarios.FirstOrDefaultAsync(u => u.NomeUsuario == nomeUsuario);
            }

            if (user == null)
            {
                ViewBag.Erro = "E-mail, nome de usuário ou senha inválidos.";
                return View();
            }

            // Se senha não estiver hashada ainda, aceita e atualiza
            if (!user.Senha.StartsWith("$2") && user.Senha == senha)
            {
                user.Senha = Utils.HashSenha(senha);
                _context.SaveChanges();
            }

            // Verifica hash
            if (!Utils.VerificarHashSenha(senha, user.Senha))
            {
                ViewBag.Erro = "E-mail, nome de usuário ou senha inválidos.";
                return View();
            }


            if (!user.Ativo)
            {
                ViewBag.Erro = "Este usuário está desativado. Contate o administrador.";
                return View();
            }

            user.UltimoLogin = DateTime.Now;
            _context.SaveChanges();

            // 🔹 Verifica se precisa alterar a senha
            if (user.AlterarSenhaProximoLogin)
            {
                TempData[TrocaSenhaUsuario] = user.Id;
                TempData[TrocaSenhaHash] = user.Senha;
                TempData[TrocaSenhaExpiracao] = (int)(DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds() / 60);
                return RedirectToAction(nameof(TrocarSenha));
            }

            // 🔑 Autenticação normal
            var claims = new List<Claim>
    {
        new Claim(ClaimTypes.Name, user.Nome),
        new Claim(ClaimTypes.Email, user.Email),
        new Claim(ClaimTypes.Role, user.Perfil ?? "Usuario")
    };

            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(identity),
                new AuthenticationProperties
                {
                    IsPersistent = true,
                    ExpiresUtc = DateTime.UtcNow.AddHours(8)
                });

            return RedirectToAction("Index", "Dashboard");
        }

        public static class Utils
        {
            // Cria hash
            public static string HashSenha(string senha)
                => BCrypt.Net.BCrypt.HashPassword(senha);

            // Verifica hash, aceita senha em texto puro se hash estiver inválido
            public static bool VerificarHashSenha(string senha, string hash)
            {
                if (string.IsNullOrEmpty(hash))
                    return false;

                // Se começar com "$2" é hash BCrypt válido
                if (hash.StartsWith("$2"))
                {
                    return BCrypt.Net.BCrypt.Verify(senha, hash);
                }
                else
                {
                    // Senha armazenada em texto puro (antigo)
                    // ⚠️ Se combinar, re-hash e salva no banco
                    if (senha == hash)
                    {
                        // Aqui você precisa re-hash e salvar no banco
                        // Mas Utils não tem acesso ao DbContext, então faça no login
                        return true;
                    }
                    return false;
                }
            }
        }


        // LOGOUT
        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction("Login");
        }

        // LISTA + CREATE USUÁRIO
        [Authorize(Roles = "Admin")]
        public IActionResult Register()
        {
            // Passa um modelo vazio para criar novo usuário
            var usuario = new Usuario();
            // Lista de usuários e últimos logs
            ViewBag.Usuarios = _context.Usuarios.ToList();
            ViewBag.Logs = _context.UsuarioLogs.OrderByDescending(l => l.Data).Take(10).ToList();
            return View("Create", usuario);
        }

        // CREATE USUÁRIO POST
        [HttpPost]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public IActionResult Register(Usuario usuario)
        {
            if (!PermissoesEstoque.PerfilValido(usuario.Perfil))
                ModelState.AddModelError("Perfil", "Selecione um perfil de acesso válido.");

            usuario.NomeUsuario = ValidarNomeUsuario(usuario.NomeUsuario, null);

            if (!ModelState.IsValid)
            {
                ViewBag.Usuarios = _context.Usuarios.ToList();
                ViewBag.Logs = _context.UsuarioLogs.OrderByDescending(l => l.Data).Take(10).ToList();
                return View("Create", usuario);
            }

            if (_context.Usuarios.Any(u => u.Email == usuario.Email))
            {
                ModelState.AddModelError("Email", "Este e-mail já está cadastrado.");
                ViewBag.Usuarios = _context.Usuarios.ToList();
                ViewBag.Logs = _context.UsuarioLogs.OrderByDescending(l => l.Data).Take(10).ToList();
                return View("Create", usuario);
            }

            usuario.Senha = Utils.HashSenha(usuario.Senha);
            _context.Usuarios.Add(usuario);
            if (!SalvarNomeUsuario())
            {
                ViewBag.Usuarios = _context.Usuarios.ToList();
                ViewBag.Logs = _context.UsuarioLogs.OrderByDescending(l => l.Data).ToList();
                return View("Create", usuario);
            }

            // Log de ação
            _context.UsuarioLogs.Add(new UsuarioLog
            {
                Usuario = User.Identity.Name,
                Acao = "Criou",
                Alvo = usuario.Nome,
                Data = DateTime.Now
            });
            _context.SaveChanges();

            TempData["Sucesso"] = "Usuário criado com sucesso!";
            return RedirectToAction("Register");
        }
        private IQueryable<Usuario>? ObterUsuarioComTrocaPendente()
        {
            if (TempData.Peek(TrocaSenhaUsuario) is not int usuarioId ||
                TempData.Peek(TrocaSenhaHash) is not string hash ||
                TempData.Peek(TrocaSenhaExpiracao) is not int expiracao ||
                expiracao <= DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60)
            {
                return null;
            }

            return _context.Usuarios.Where(u =>
                u.Id == usuarioId && u.Senha == hash && u.Ativo && u.AlterarSenhaProximoLogin);
        }

        [HttpGet]
        [AllowAnonymous]
        public async Task<IActionResult> TrocarSenha()
        {
            var usuario = ObterUsuarioComTrocaPendente();
            if (usuario == null || !await usuario.AnyAsync())
                return RedirectToAction(nameof(Login));

            return View(new TrocarSenhaViewModel());
        }

        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> TrocarSenha(TrocarSenhaViewModel vm)
        {
            var usuario = ObterUsuarioComTrocaPendente();
            if (usuario == null || !await usuario.AnyAsync())
                return RedirectToAction(nameof(Login));

            if (!ModelState.IsValid)
                return View(vm);

            if (vm.NovaSenha != vm.ConfirmarSenha)
            {
                ModelState.AddModelError(nameof(vm.ConfirmarSenha), "As senhas não conferem.");
                return View(vm);
            }

            var novoHash = Utils.HashSenha(vm.NovaSenha);
            var alterados = await usuario.ExecuteUpdateAsync(update => update
                .SetProperty(u => u.Senha, novoHash)
                .SetProperty(u => u.AlterarSenhaProximoLogin, false));

            if (alterados == 1)
                TempData["Sucesso"] = "Senha alterada com sucesso! Faça login novamente.";

            return RedirectToAction(nameof(Login));
        }



    }
}
