using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MailQueue : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "mail_queue_id",
                schema: "corebackend",
                table: "event_guest_mail_attempts",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "mail_queue",
                schema: "corebackend",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    queue_type = table.Column<string>(type: "text", nullable: false),
                    mail_type = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    idempotency_key = table.Column<string>(type: "text", nullable: false),
                    event_id = table.Column<long>(type: "bigint", nullable: true),
                    event_guest_id = table.Column<long>(type: "bigint", nullable: true),
                    initiated_by_user_id = table.Column<long>(type: "bigint", nullable: true),
                    initiated_by_login_id = table.Column<long>(type: "bigint", nullable: true),
                    password_token_id = table.Column<long>(type: "bigint", nullable: true),
                    recipient_email = table.Column<string>(type: "text", nullable: false),
                    companion_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                    invitation_hash = table.Column<string>(type: "text", nullable: true),
                    attempt_count = table.Column<int>(type: "integer", nullable: false),
                    max_attempts = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    available_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    locked_by = table.Column<Guid>(type: "uuid", nullable: true),
                    lease_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_error = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mail_queue", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "password_mail_attempts",
                schema: "corebackend",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    mail_queue_id = table.Column<long>(type: "bigint", nullable: true),
                    login_id = table.Column<long>(type: "bigint", nullable: false),
                    initiated_by_login_id = table.Column<long>(type: "bigint", nullable: true),
                    mail_type = table.Column<string>(type: "text", nullable: false),
                    recipient_email = table.Column<string>(type: "text", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    error_code = table.Column<string>(type: "text", nullable: true),
                    error_message = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_password_mail_attempts", x => x.id);
                    table.ForeignKey(
                        name: "FK_password_mail_attempts_mail_queue_mail_queue_id",
                        column: x => x.mail_queue_id,
                        principalSchema: "corebackend",
                        principalTable: "mail_queue",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_event_guest_mail_attempts_mail_queue_id",
                schema: "corebackend",
                table: "event_guest_mail_attempts",
                column: "mail_queue_id");

            migrationBuilder.CreateIndex(
                name: "IX_mail_queue_completed_at",
                schema: "corebackend",
                table: "mail_queue",
                column: "completed_at");

            migrationBuilder.CreateIndex(
                name: "IX_mail_queue_idempotency_key",
                schema: "corebackend",
                table: "mail_queue",
                column: "idempotency_key",
                unique: true,
                filter: "status IN ('pending','processing','retry')");

            migrationBuilder.CreateIndex(
                name: "IX_mail_queue_lease_until",
                schema: "corebackend",
                table: "mail_queue",
                column: "lease_until",
                filter: "status = 'processing'");

            migrationBuilder.CreateIndex(
                name: "IX_mail_queue_queue_type_available_at_id",
                schema: "corebackend",
                table: "mail_queue",
                columns: new[] { "queue_type", "available_at", "id" },
                filter: "status IN ('pending','retry')");

            migrationBuilder.CreateIndex(
                name: "IX_password_mail_attempts_mail_queue_id",
                schema: "corebackend",
                table: "password_mail_attempts",
                column: "mail_queue_id");

            migrationBuilder.AddForeignKey(
                name: "FK_event_guest_mail_attempts_mail_queue_mail_queue_id",
                schema: "corebackend",
                table: "event_guest_mail_attempts",
                column: "mail_queue_id",
                principalSchema: "corebackend",
                principalTable: "mail_queue",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_event_guest_mail_attempts_mail_queue_mail_queue_id",
                schema: "corebackend",
                table: "event_guest_mail_attempts");

            migrationBuilder.DropTable(
                name: "password_mail_attempts",
                schema: "corebackend");

            migrationBuilder.DropTable(
                name: "mail_queue",
                schema: "corebackend");

            migrationBuilder.DropIndex(
                name: "IX_event_guest_mail_attempts_mail_queue_id",
                schema: "corebackend",
                table: "event_guest_mail_attempts");

            migrationBuilder.DropColumn(
                name: "mail_queue_id",
                schema: "corebackend",
                table: "event_guest_mail_attempts");
        }
    }
}
