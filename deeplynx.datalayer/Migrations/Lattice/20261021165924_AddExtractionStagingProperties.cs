using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace deeplynx.datalayer.Migrations.Lattice
{
    /// <inheritdoc />
    public partial class AddExtractionStagingProperties : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "properties",
                schema: "lattice",
                table: "extraction_relationships",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "properties",
                schema: "lattice",
                table: "extraction_edges",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "properties",
                schema: "lattice",
                table: "extraction_classes",
                type: "jsonb",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "properties",
                schema: "lattice",
                table: "extraction_relationships");

            migrationBuilder.DropColumn(
                name: "properties",
                schema: "lattice",
                table: "extraction_edges");

            migrationBuilder.DropColumn(
                name: "properties",
                schema: "lattice",
                table: "extraction_classes");
        }
    }
}
