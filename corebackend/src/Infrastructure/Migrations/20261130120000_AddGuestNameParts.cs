using Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Infrastructure.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261130120000_AddGuestNameParts")]
public sealed class AddGuestNameParts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        foreach (var column in new[] { "surname", "first_name", "patronymic" })
        {
            migrationBuilder.AddColumn<string>(
                name: column, schema: "corebackend", table: "guests",
                type: "character varying(255)", maxLength: 255, nullable: false, defaultValue: "");
        }

        migrationBuilder.Sql("""
            UPDATE corebackend.guests AS person
            SET surname = COALESCE(source.parts[1], ''),
                first_name = COALESCE(source.parts[2], ''),
                patronymic = COALESCE(array_to_string(source.parts[3:], ' '), '')
            FROM (
                SELECT id, regexp_split_to_array(regexp_replace(name, '^[[:space:]]+|[[:space:]]+$', '', 'g'), '[[:space:]]+') AS parts
                FROM corebackend.guests
            ) AS source
            WHERE source.id = person.id;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var column in new[] { "surname", "first_name", "patronymic" })
            migrationBuilder.DropColumn(name: column, schema: "corebackend", table: "guests");
    }
}
