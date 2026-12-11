using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstoqueProd.Migrations
{
    /// <inheritdoc />
    public partial class DevolucaoVinculadaSaida : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "SaidaOriginalId",
                table: "Movimentacoes",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Movimentacoes_SaidaOriginalId",
                table: "Movimentacoes",
                column: "SaidaOriginalId",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Movimentacoes_Movimentacoes_SaidaOriginalId",
                table: "Movimentacoes",
                column: "SaidaOriginalId",
                principalTable: "Movimentacoes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Movimentacoes_Movimentacoes_SaidaOriginalId",
                table: "Movimentacoes");

            migrationBuilder.DropIndex(
                name: "IX_Movimentacoes_SaidaOriginalId",
                table: "Movimentacoes");

            migrationBuilder.DropColumn(
                name: "SaidaOriginalId",
                table: "Movimentacoes");
        }
    }
}
