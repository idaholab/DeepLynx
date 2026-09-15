using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace deeplynx.datalayer.Migrations
{
    /// <inheritdoc />
    public partial class TrimTagNames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
                UPDATE deeplynx.tags
                SET name = regexp_replace(btrim(name), '\s+', ' ', 'g')
                WHERE name <> regexp_replace(btrim(name), '\s+', ' ', 'g')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // No-op: trimming whitespace is not reversible.
            // The original leading/trailing spaces cannot be restored.
        }
    }
}
