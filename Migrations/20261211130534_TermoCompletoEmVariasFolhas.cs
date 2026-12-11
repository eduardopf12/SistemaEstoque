using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstoqueProd.Migrations
{
    /// <inheritdoc />
    public partial class TermoCompletoEmVariasFolhas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "Patrimonios",
                table: "TermosEquipamentosEmitidos",
                type: "varchar(6100)",
                maxLength: 6100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "varchar(860)",
                oldMaxLength: 860)
                .Annotation("MySql:CharSet", "utf8mb4")
                .OldAnnotation("MySql:CharSet", "utf8mb4");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "Patrimonios",
                table: "TermosEquipamentosEmitidos",
                type: "varchar(860)",
                maxLength: 860,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "varchar(6100)",
                oldMaxLength: 6100)
                .Annotation("MySql:CharSet", "utf8mb4")
                .OldAnnotation("MySql:CharSet", "utf8mb4");
        }
    }
}
