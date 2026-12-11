using Estoque.Models;
using Microsoft.EntityFrameworkCore;

namespace Estoque.Data
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options)
            : base(options)
        {
        }

        public DbSet<TermoEquipamentosEmitido> TermosEquipamentosEmitidos => Set<TermoEquipamentosEmitido>();
        public DbSet<Produto> Produtos { get; set; }
        public DbSet<Movimentacao> Movimentacoes { get; set; }
        public DbSet<Usuario> Usuarios { get; set; }
        public DbSet<UsuarioLog> UsuarioLogs { get; set; }
        public DbSet<Auditoria> Auditorias { get; set; }
        public DbSet<BackupLog> BackupLogs { get; set; }
        public DbSet<AtualizacaoSistema> AtualizacoesSistema { get; set; }





        public DbSet<ConferenciaInventario> ConferenciasInventario { get; set; }
        public DbSet<ContagemInventario> ContagensInventario { get; set; }
        public DbSet<LocalPatrimonio> LocaisPatrimonio { get; set; }
        public DbSet<TransferenciaPatrimonio> TransferenciasPatrimonio { get; set; }

        public DbSet<LoteMovimentacao> LotesMovimentacao { get; set; }
        public DbSet<EstornoMovimentacao> EstornosMovimentacao { get; set; }

        public DbSet<EquipamentoTi> EquipamentosTi { get; set; }
        public DbSet<AtendimentoTi> AtendimentosTi { get; set; }
        public DbSet<ChamadoGarantia> ChamadosGarantia { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Movimentacao>().HasIndex(m => m.SaidaOriginalId).IsUnique();
            modelBuilder.Entity<Movimentacao>().HasOne<Movimentacao>().WithMany()
                .HasForeignKey(m => m.SaidaOriginalId).OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<LoteMovimentacao>().HasMany(l => l.Movimentacoes).WithOne()
                .HasForeignKey(m => m.LoteMovimentacaoId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<EstornoMovimentacao>().HasIndex(e => e.MovimentacaoCompensatoriaId).IsUnique();
            modelBuilder.Entity<EstornoMovimentacao>().HasOne<Movimentacao>().WithMany()
                .HasForeignKey(e => e.MovimentacaoOriginalId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<EstornoMovimentacao>().HasOne<Movimentacao>().WithMany()
                .HasForeignKey(e => e.MovimentacaoCompensatoriaId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<Usuario>().HasIndex(u => u.NomeUsuario).IsUnique();
            modelBuilder.Entity<ChamadoGarantia>().HasIndex(c => new { c.Patrimonio, c.Ticket }).IsUnique();
            modelBuilder.Entity<Produto>().Property(p => p.Estoque).IsConcurrencyToken();

            modelBuilder.Entity<AtendimentoTi>().HasIndex(a => new { a.Patrimonio, a.RecebidoEm });
            modelBuilder.Entity<AtendimentoTi>().HasIndex(a => new { a.DevolvidoEm, a.RecebidoEm });
            modelBuilder.Entity<EquipamentoTi>().HasIndex(e => e.GarantiaAte);

            modelBuilder.Entity<ContagemInventario>()
                .HasIndex(c => new { c.ConferenciaInventarioId, c.ProdutoId, c.Setor }).IsUnique();
            modelBuilder.Entity<TransferenciaPatrimonio>()
                .HasIndex(t => new { t.Patrimonio, t.Id });

            modelBuilder.Entity<Movimentacao>()
                .HasOne(m => m.Produto)
                .WithMany(p => p.Movimentacoes)
                .HasForeignKey(m => m.ProdutoId);

            modelBuilder.Entity<Usuario>().HasData(
    new Usuario
    {
        Id = 1,
        Nome = "Administrador",
        Email = "admin@admin.com",
        Senha = "$2a$11$iqnemr1P1zG6xv/Kfd5k4urvblE88BCQEpz93eZ2CvpSqF5ShlJMe",
        Perfil = "Admin",
        Ativo = true,
        AlterarSenhaProximoLogin = false
    }
);





        }

    }


}
