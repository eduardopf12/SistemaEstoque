using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstoqueProd.Migrations
{
    /// <inheritdoc />
    public partial class FilaAtendimentoTi : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Etapa",
                table: "AtendimentosTi",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "TecnicoId",
                table: "AtendimentosTi",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Versao",
                table: "AtendimentosTi",
                type: "int",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Etapa",
                table: "AtendimentosTi");

            migrationBuilder.DropColumn(
                name: "TecnicoId",
                table: "AtendimentosTi");

            migrationBuilder.DropColumn(
                name: "Versao",
                table: "AtendimentosTi");
        }
    }
}
