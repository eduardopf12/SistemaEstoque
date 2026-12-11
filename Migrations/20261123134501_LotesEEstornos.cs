using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstoqueProd.Migrations
{
    /// <inheritdoc />
    public partial class LotesEEstornos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "LoteMovimentacaoId",
                table: "Movimentacoes",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "EstornosMovimentacao",
                columns: table => new
                {
                    MovimentacaoOriginalId = table.Column<int>(type: "int", nullable: false),
                    MovimentacaoCompensatoriaId = table.Column<int>(type: "int", nullable: false),
                    Motivo = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Responsavel = table.Column<string>(type: "varchar(256)", maxLength: 256, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Data = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EstornosMovimentacao", x => x.MovimentacaoOriginalId);
                    table.ForeignKey(
                        name: "FK_EstornosMovimentacao_Movimentacoes_MovimentacaoCompensatoria~",
                        column: x => x.MovimentacaoCompensatoriaId,
                        principalTable: "Movimentacoes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EstornosMovimentacao_Movimentacoes_MovimentacaoOriginalId",
                        column: x => x.MovimentacaoOriginalId,
                        principalTable: "Movimentacoes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "LotesMovimentacao",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    Responsavel = table.Column<string>(type: "varchar(256)", maxLength: 256, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Data = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LotesMovimentacao", x => x.Id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_Movimentacoes_LoteMovimentacaoId",
                table: "Movimentacoes",
                column: "LoteMovimentacaoId");

            migrationBuilder.CreateIndex(
                name: "IX_EstornosMovimentacao_MovimentacaoCompensatoriaId",
                table: "EstornosMovimentacao",
                column: "MovimentacaoCompensatoriaId",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Movimentacoes_LotesMovimentacao_LoteMovimentacaoId",
                table: "Movimentacoes",
                column: "LoteMovimentacaoId",
                principalTable: "LotesMovimentacao",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Movimentacoes_LotesMovimentacao_LoteMovimentacaoId",
                table: "Movimentacoes");

            migrationBuilder.DropTable(
                name: "EstornosMovimentacao");

            migrationBuilder.DropTable(
                name: "LotesMovimentacao");

            migrationBuilder.DropIndex(
                name: "IX_Movimentacoes_LoteMovimentacaoId",
                table: "Movimentacoes");

            migrationBuilder.DropColumn(
                name: "LoteMovimentacaoId",
                table: "Movimentacoes");
        }
    }
}
