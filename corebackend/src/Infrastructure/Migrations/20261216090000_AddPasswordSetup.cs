using Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Infrastructure.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261216090000_AddPasswordSetup")]
public sealed class AddPasswordSetup : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "account_email",
            schema: "corebackend",
            table: "logins",
            type: "character varying(255)",
            maxLength: 255,
            nullable: true);

        migrationBuilder.Sql("""
            UPDATE corebackend.logins AS login
            SET account_email = (
                SELECT users.email
                FROM corebackend.users AS users
                WHERE users.login_id = login.id
                  AND users.email IS NOT NULL
                  AND btrim(users.email) <> ''
                ORDER BY users.created_at DESC, users.id DESC
                LIMIT 1
            )
            WHERE login.account_email IS NULL
              AND EXISTS (
                  SELECT 1 FROM corebackend.users AS users
                  WHERE users.login_id = login.id
                    AND users.email IS NOT NULL
                    AND btrim(users.email) <> ''
              );
            """);

        migrationBuilder.CreateTable(
            name: "password_setup_tokens",
            schema: "corebackend",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", Npgsql.EntityFrameworkCore.PostgreSQL.Metadata.NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                login_id = table.Column<long>(type: "bigint", nullable: false),
                token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                purpose = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                recipient_email = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                invalidated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                email_sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                send_error = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                initiated_by_login_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_password_setup_tokens", x => x.id);
                table.ForeignKey(
                    name: "FK_password_setup_tokens_logins_login_id",
                    column: x => x.login_id,
                    principalSchema: "corebackend",
                    principalTable: "logins",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_password_setup_tokens_login_id_created_at",
            schema: "corebackend",
            table: "password_setup_tokens",
            columns: new[] { "login_id", "created_at" });

        migrationBuilder.CreateIndex(
            name: "IX_password_setup_tokens_token_hash",
            schema: "corebackend",
            table: "password_setup_tokens",
            column: "token_hash",
            unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "password_setup_tokens", schema: "corebackend");
        migrationBuilder.DropColumn(name: "account_email", schema: "corebackend", table: "logins");
    }
}
