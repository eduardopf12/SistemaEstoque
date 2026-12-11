using Microsoft.EntityFrameworkCore.Migrations;

namespace EstoqueProd.Migrations;

public partial class NormalizarEstoqueMinimo : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("UPDATE Produtos SET EstoqueMinimo = 1 WHERE EstoqueMinimo < 1;");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Os limites originais não são recuperáveis após a normalização.
    }
}
