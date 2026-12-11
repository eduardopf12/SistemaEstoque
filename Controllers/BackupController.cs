using Estoque.Data;
using Estoque.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;


namespace EstoqueWeb.Controllers
{
    [Authorize(Roles = "Admin")]
    public class BackupController : Controller

    {
        private readonly AppDbContext _context;
        private readonly string pastaBackup;
        private readonly string conexaoBackup;

        public BackupController(AppDbContext context, IWebHostEnvironment env, IConfiguration configuracao)
        {
            _context = context;
            // A conexão já aberta pelo EF pode omitir a senha quando lida novamente.
            conexaoBackup = configuracao.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException("A conexão com o banco não foi configurada.");
            // Backups contêm dados sensíveis e não podem ser servidos como arquivos estáticos.
            pastaBackup = Path.Combine(env.ContentRootPath, "App_Data", "backups");

            if (!Directory.Exists(pastaBackup))
                Directory.CreateDirectory(pastaBackup);
        }

        // 📄 Página principal
        [HttpGet]
        public async Task<IActionResult> Index(string? arquivo, CancellationToken ct)
        {
            var backups = Directory.GetFiles(pastaBackup, "*.sql")
                                   .Select(f => new FileInfo(f))
                                   .OrderByDescending(f => f.LastWriteTime).ThenBy(f => f.Name)
                                   .ToList();

            arquivo = arquivo?.Trim() ?? "";
            ViewBag.Arquivo = arquivo;
            ViewBag.TotalArquivos = backups.Count;
            ViewBag.UltimaCopia = backups.FirstOrDefault()?.LastWriteTime;
            ViewBag.UltimoTeste = await _context.BackupLogs.AsNoTracking()
                .Where(l => l.Acao == "Teste de restauração").OrderByDescending(l => l.Data)
                .ThenByDescending(l => l.Id).FirstOrDefaultAsync(ct);
            return View(arquivo.Length == 0 ? backups : backups.Where(f => f.Name.Contains(arquivo, StringComparison.OrdinalIgnoreCase)).ToList());
        }

        // 💾 BACKUP
        [HttpPost, ValidateAntiForgeryToken]
        public IActionResult FazerBackup()
        {
            string fileName = $"backup_{DateTime.Now:yyyyMMdd_HHmmss}.sql";

            try
            {
                string fullPath = Path.Combine(pastaBackup, fileName);

                using var conn = new MySqlConnection(conexaoBackup);
                using var cmd = new MySqlCommand();
                using var mb = new MySqlBackup(cmd);

                cmd.Connection = conn;
                conn.Open();

                mb.ExportToFile(fullPath);

                _context.BackupLogs.Add(new BackupLog
                {
                    Acao = "Backup",
                    Arquivo = fileName,
                    Usuario = User.Identity!.Name!
                });

                _context.SaveChanges();

                TempData["Mensagem"] = "Backup realizado com sucesso!";
            }
            catch (Exception ex)
            {
                _context.BackupLogs.Add(new BackupLog
                {
                    Acao = "Backup",
                    Arquivo = fileName,
                    Usuario = User.Identity!.Name!,
                    Status = "Erro",
                    MensagemErro = ex.Message
                });

                _context.SaveChanges();

                TempData["Erro"] = ex.Message;
            }

            return RedirectToAction("Index");
        }


        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> AnexarBackup(IFormFile? arquivoBackup, CancellationToken ct)
        {
            const long tamanhoMaximo = 25L * 1024 * 1024;
            if (arquivoBackup is null || arquivoBackup.Length == 0 ||
                arquivoBackup.Length > tamanhoMaximo ||
                !string.Equals(Path.GetExtension(arquivoBackup.FileName), ".sql", StringComparison.OrdinalIgnoreCase))
            {
                TempData["Erro"] = "Selecione um arquivo .sql de até 25 MB.";
                return RedirectToAction(nameof(Index));
            }

            var nome = $"backup_anexado_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}.sql";
            var destino = Path.Combine(pastaBackup, nome);
            var temporario = destino + ".upload";

            try
            {
                await using (var stream = new FileStream(temporario, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    await arquivoBackup.CopyToAsync(stream, ct);

                System.IO.File.Move(temporario, destino);
                TempData["Mensagem"] = "Backup anexado. Abra Mais ações → Restaurar banco para prosseguir.";
                return RedirectToAction(nameof(Index), new { arquivo = nome });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                TempData["Erro"] = "Não foi possível guardar o backup no servidor.";
                return RedirectToAction(nameof(Index));
            }
            finally
            {
                if (System.IO.File.Exists(temporario))
                    System.IO.File.Delete(temporario);
            }
        }

        // ♻️ RESTAURAR

        [HttpPost, ValidateAntiForgeryToken]
        public IActionResult RestaurarBackup(string fileName)
        {
            if (!NomeBackupValido(fileName))
            {
                TempData["Erro"] = "Nome do arquivo inválido.";
                return RedirectToAction("Index");
            }

            string fullPath = Path.Combine(pastaBackup, Path.GetFileName(fileName));

            if (!System.IO.File.Exists(fullPath))
            {
                TempData["Erro"] = "Arquivo de backup não encontrado.";
                return RedirectToAction("Index");
            }

            try
            {
                using var conn = new MySqlConnection(conexaoBackup);
                using var cmd = new MySqlCommand();
                using var mb = new MySqlBackup(cmd);

                cmd.Connection = conn;
                conn.Open();

                mb.ImportFromFile(fullPath);

                _context.BackupLogs.Add(new BackupLog
                {
                    Acao = "Restore",
                    Arquivo = fileName,
                    Usuario = User.Identity!.Name!,
                    Status = "Sucesso"
                });

                _context.SaveChanges();

                TempData["Mensagem"] = "Banco restaurado com sucesso!";
            }
            catch (Exception ex)
            {
                _context.BackupLogs.Add(new BackupLog
                {
                    Acao = "Restore",
                    Arquivo = fileName,
                    Usuario = User.Identity!.Name!,
                    Status = "Erro",
                    MensagemErro = ex.Message
                });

                _context.SaveChanges();

                TempData["Erro"] = "Erro ao restaurar: " + ex.Message;
            }

            return RedirectToAction("Index");
        }




        // ⬇️ DOWNLOAD
        public IActionResult DownloadBackup(string fileName)
        {
            if (!NomeBackupValido(fileName))
                return BadRequest();

            fileName = Path.GetFileName(fileName);
            string fullPath = Path.Combine(pastaBackup, fileName);
            if (!System.IO.File.Exists(fullPath))
                return NotFound();

            return PhysicalFile(fullPath, "application/sql", fileName);
        }

        [HttpGet]
        public async Task<IActionResult> Historico(string? busca, string? status, int pagina = 1, CancellationToken ct = default)
        {
            const int porPagina = 25;
            busca = busca?.Trim() ?? "";
            status = status is "Sucesso" or "Erro" ? status : "";
            if (busca.Length > 180) return BadRequest("Use até 180 caracteres para buscar.");

            var consulta = _context.BackupLogs.AsNoTracking();
            if (busca.Length > 0) consulta = consulta.Where(l => l.Arquivo.Contains(busca) || l.Usuario.Contains(busca));
            if (status.Length > 0) consulta = consulta.Where(l => l.Status == status);
            var total = await consulta.CountAsync(ct);
            var paginas = Math.Max(1, (int)Math.Ceiling(total / (double)porPagina));
            pagina = Math.Clamp(pagina, 1, paginas);

            var logs = await consulta.OrderByDescending(l => l.Data).ThenByDescending(l => l.Id)
                .Skip((pagina - 1) * porPagina).Take(porPagina).ToListAsync(ct);
            IReadOnlySet<string> arquivos = Directory.EnumerateFiles(pastaBackup, "*.sql")
                .Select(f => Path.GetFileName(f)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return View(new HistoricoBackups(logs, arquivos, busca, status, total, pagina, paginas));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ExcluirBackup(string fileName)
        {
            if (!NomeBackupValido(fileName))
            {
                TempData["Erro"] = "Nome do arquivo inválido.";
                return RedirectToAction(nameof(Historico));
            }

            try
            {
                // 📁 Caminho do arquivo
                fileName = Path.GetFileName(fileName);
                string fullPath = Path.Combine(pastaBackup, fileName);

                // 🗑️ Apaga o arquivo físico
                if (System.IO.File.Exists(fullPath))
                    System.IO.File.Delete(fullPath);

                // 🧹 REMOVE O LOG DO BANCO
                var log = await _context.BackupLogs
                    .FirstOrDefaultAsync(l => l.Arquivo == fileName && l.Acao == "Backup");

                if (log != null)
                {
                    _context.BackupLogs.Remove(log);
                    await _context.SaveChangesAsync();
                }

                TempData["Mensagem"] = "Backup excluído com sucesso!";
            }
            catch (Exception ex)
            {
                TempData["Erro"] = "Erro ao excluir backup: " + ex.Message;
            }

            return RedirectToAction(nameof(Historico));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> RegistrarTeste(string? fileName, string? resultado, string? observacao,
            bool ambienteIsolado, CancellationToken ct)
        {
            observacao = observacao?.Trim() ?? "";
            if (!NomeBackupValido(fileName) || !ambienteIsolado || resultado is not ("Sucesso" or "Erro") ||
                observacao.Length > 500 || (resultado == "Erro" && observacao.Length == 0))
            {
                TempData["Erro"] = "Confirme o uso de um ambiente isolado e informe o resultado. Descreva a falha quando houver erro.";
                return RedirectToAction(nameof(Index), new { arquivo = fileName });
            }

            if (!System.IO.File.Exists(Path.Combine(pastaBackup, fileName!)))
            {
                TempData["Erro"] = "O arquivo de backup não está mais disponível.";
                return RedirectToAction(nameof(Index));
            }

            _context.BackupLogs.Add(new BackupLog
            {
                Acao = "Teste de restauração",
                Arquivo = fileName!,
                Status = resultado,
                MensagemErro = observacao.Length == 0 ? null : observacao,
                Usuario = User.Identity?.Name ?? "Administrador",
                Data = DateTime.Now
            });
            await _context.SaveChangesAsync(ct);
            TempData["Mensagem"] = "Resultado do teste de restauração registrado.";
            return RedirectToAction(nameof(Index), new { arquivo = fileName });
        }

        private static bool NomeBackupValido(string? fileName) =>
            !string.IsNullOrWhiteSpace(fileName) &&
            string.Equals(fileName, Path.GetFileName(fileName), StringComparison.Ordinal) &&
            string.Equals(Path.GetExtension(fileName), ".sql", StringComparison.OrdinalIgnoreCase);



    }
}
