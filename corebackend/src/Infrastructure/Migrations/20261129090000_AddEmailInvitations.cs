using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddEmailInvitations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "consent_accepted_at",
                schema: "corebackend",
                table: "guests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "consent_document_id",
                schema: "corebackend",
                table: "guests",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "delivery_owner_guest_id",
                schema: "corebackend",
                table: "guests",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "invitation_email",
                schema: "corebackend",
                table: "guests",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "invitation_page_snapshot",
                schema: "corebackend",
                table: "guests",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "invitation_response_at",
                schema: "corebackend",
                table: "guests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "invitation_sent_at",
                schema: "corebackend",
                table: "guests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "invitation_ticket_snapshot",
                schema: "corebackend",
                table: "guests",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "invitation_token_hash",
                schema: "corebackend",
                table: "guests",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "manager_approved",
                schema: "corebackend",
                table: "guests",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ticket_sent_at",
                schema: "corebackend",
                table: "guests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "consent_documents",
                schema: "corebackend",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    event_id = table.Column<long>(type: "bigint", nullable: false),
                    file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    data = table.Column<byte[]>(type: "bytea", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_consent_documents", x => x.id);
                    table.ForeignKey(
                        name: "FK_consent_documents_events_event_id",
                        column: x => x.event_id,
                        principalSchema: "corebackend",
                        principalTable: "events",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "guest_tickets",
                schema: "corebackend",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    guest_id = table.Column<long>(type: "bigint", nullable: false),
                    template_snapshot = table.Column<string>(type: "text", nullable: false),
                    data = table.Column<byte[]>(type: "bytea", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_guest_tickets", x => x.id);
                    table.ForeignKey(
                        name: "FK_guest_tickets_guests_guest_id",
                        column: x => x.guest_id,
                        principalSchema: "corebackend",
                        principalTable: "guests",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "invitation_templates",
                schema: "corebackend",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    event_id = table.Column<long>(type: "bigint", nullable: false),
                    kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    background_image_id = table.Column<long>(type: "bigint", nullable: true),
                    text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    text_color = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    font_size = table.Column<int>(type: "integer", nullable: false),
                    is_default = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_invitation_templates", x => x.id);
                    table.ForeignKey(
                        name: "FK_invitation_templates_events_event_id",
                        column: x => x.event_id,
                        principalSchema: "corebackend",
                        principalTable: "events",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_invitation_templates_images_background_image_id",
                        column: x => x.background_image_id,
                        principalSchema: "corebackend",
                        principalTable: "images",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_guests_consent_document_id",
                schema: "corebackend",
                table: "guests",
                column: "consent_document_id");

            migrationBuilder.CreateIndex(
                name: "IX_guests_delivery_owner_guest_id",
                schema: "corebackend",
                table: "guests",
                column: "delivery_owner_guest_id");

            migrationBuilder.CreateIndex(
                name: "IX_guests_invitation_token_hash",
                schema: "corebackend",
                table: "guests",
                column: "invitation_token_hash",
                unique: true,
                filter: "invitation_token_hash IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_consent_documents_event_id",
                schema: "corebackend",
                table: "consent_documents",
                column: "event_id");

            migrationBuilder.CreateIndex(
                name: "IX_guest_tickets_guest_id",
                schema: "corebackend",
                table: "guest_tickets",
                column: "guest_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_invitation_templates_background_image_id",
                schema: "corebackend",
                table: "invitation_templates",
                column: "background_image_id");

            migrationBuilder.CreateIndex(
                name: "IX_invitation_templates_event_id_kind",
                schema: "corebackend",
                table: "invitation_templates",
                columns: new[] { "event_id", "kind" },
                unique: true,
                filter: "is_default");

            migrationBuilder.AddForeignKey(
                name: "FK_guests_consent_documents_consent_document_id",
                schema: "corebackend",
                table: "guests",
                column: "consent_document_id",
                principalSchema: "corebackend",
                principalTable: "consent_documents",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_guests_guests_delivery_owner_guest_id",
                schema: "corebackend",
                table: "guests",
                column: "delivery_owner_guest_id",
                principalSchema: "corebackend",
                principalTable: "guests",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
            migrationBuilder.Sql("UPDATE corebackend.guests SET manager_approved = true WHERE status IN ('approved', 'invited')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_guests_consent_documents_consent_document_id",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropForeignKey(
                name: "FK_guests_guests_delivery_owner_guest_id",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropTable(
                name: "consent_documents",
                schema: "corebackend");

            migrationBuilder.DropTable(
                name: "guest_tickets",
                schema: "corebackend");

            migrationBuilder.DropTable(
                name: "invitation_templates",
                schema: "corebackend");

            migrationBuilder.DropIndex(
                name: "IX_guests_consent_document_id",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropIndex(
                name: "IX_guests_delivery_owner_guest_id",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropIndex(
                name: "IX_guests_invitation_token_hash",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropColumn(
                name: "consent_accepted_at",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropColumn(
                name: "consent_document_id",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropColumn(
                name: "delivery_owner_guest_id",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropColumn(
                name: "invitation_email",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropColumn(
                name: "invitation_page_snapshot",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropColumn(
                name: "invitation_response_at",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropColumn(
                name: "invitation_sent_at",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropColumn(
                name: "invitation_ticket_snapshot",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropColumn(
                name: "invitation_token_hash",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropColumn(
                name: "manager_approved",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropColumn(
                name: "ticket_sent_at",
                schema: "corebackend",
                table: "guests");
        }
    }
}
