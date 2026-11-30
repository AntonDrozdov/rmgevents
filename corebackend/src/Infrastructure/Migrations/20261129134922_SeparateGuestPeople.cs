using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SeparateGuestPeople : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Preserve every participation before EF separates the existing physical table.
            migrationBuilder.Sql("CREATE TEMP TABLE guest_storage_source ON COMMIT DROP AS SELECT * FROM corebackend.guests");
            migrationBuilder.DropForeignKey(
                name: "FK_consent_documents_events_event_id",
                schema: "corebackend",
                table: "consent_documents");

            migrationBuilder.DropForeignKey(
                name: "FK_guest_categories_categories_category_id",
                schema: "corebackend",
                table: "guest_categories");

            migrationBuilder.DropForeignKey(
                name: "FK_guest_categories_guests_guest_id",
                schema: "corebackend",
                table: "guest_categories");

            migrationBuilder.DropForeignKey(
                name: "FK_guest_decisions_guests_guest_id",
                schema: "corebackend",
                table: "guest_decisions");

            migrationBuilder.DropForeignKey(
                name: "FK_guest_decisions_users_actor_user_id",
                schema: "corebackend",
                table: "guest_decisions");

            migrationBuilder.DropForeignKey(
                name: "FK_guest_tags_guests_guest_id",
                schema: "corebackend",
                table: "guest_tags");

            migrationBuilder.DropForeignKey(
                name: "FK_guest_tags_tags_tag_id",
                schema: "corebackend",
                table: "guest_tags");

            migrationBuilder.DropForeignKey(
                name: "FK_guest_tickets_guests_guest_id",
                schema: "corebackend",
                table: "guest_tickets");

            migrationBuilder.DropForeignKey(
                name: "FK_guests_events_event_id",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropForeignKey(
                name: "FK_guests_groups_group_id",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropForeignKey(
                name: "FK_guests_guests_delivery_owner_guest_id",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropForeignKey(
                name: "FK_guests_guests_parent_guest_id",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropForeignKey(
                name: "FK_guests_placements_placement_id",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropForeignKey(
                name: "FK_guests_users_created_by_user_id",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropForeignKey(
                name: "FK_guests_users_deleted_by_user_id",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropIndex(
                name: "IX_guests_created_by_user_id",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropIndex(
                name: "IX_guests_deleted_by_user_id",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropIndex(
                name: "IX_guests_delivery_owner_guest_id",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropIndex(
                name: "IX_guests_event_id_created_at",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropIndex(
                name: "IX_guests_event_id_is_deleted",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropIndex(
                name: "IX_guests_event_id_status_created_at",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropIndex(
                name: "IX_guests_group_id",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropIndex(
                name: "IX_guests_invitation_token_hash",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropIndex(
                name: "IX_guests_parent_guest_id",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropIndex(
                name: "IX_guests_placement_id_placement_seat_number",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropIndex(
                name: "IX_guests_public_id",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropPrimaryKey(
                name: "PK_guest_tickets",
                schema: "corebackend",
                table: "guest_tickets");

            migrationBuilder.DropIndex(
                name: "IX_guest_tickets_guest_id",
                schema: "corebackend",
                table: "guest_tickets");

            migrationBuilder.DropPrimaryKey(
                name: "PK_guest_tags",
                schema: "corebackend",
                table: "guest_tags");

            migrationBuilder.DropPrimaryKey(
                name: "PK_guest_decisions",
                schema: "corebackend",
                table: "guest_decisions");

            migrationBuilder.DropPrimaryKey(
                name: "PK_guest_categories",
                schema: "corebackend",
                table: "guest_categories");

            migrationBuilder.DropColumn(
                name: "approved_at",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropColumn(
                name: "created_by_user_id",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropColumn(
                name: "deleted_at",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropColumn(
                name: "deleted_by_user_id",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropColumn(
                name: "delivery_owner_guest_id",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropColumn(
                name: "event_id",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropColumn(
                name: "group_id",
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
                name: "is_deleted",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropColumn(
                name: "manager_approved",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropColumn(
                name: "meta",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropColumn(
                name: "parent_guest_id",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropColumn(
                name: "placement_id",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropColumn(
                name: "placement_seat_number",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropColumn(
                name: "public_id",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropColumn(
                name: "status",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropColumn(
                name: "ticket_sent_at",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.RenameTable(
                name: "guest_tickets",
                schema: "corebackend",
                newName: "event_guest_tickets",
                newSchema: "corebackend");

            migrationBuilder.RenameTable(
                name: "guest_tags",
                schema: "corebackend",
                newName: "event_guest_tags",
                newSchema: "corebackend");

            migrationBuilder.RenameTable(
                name: "guest_decisions",
                schema: "corebackend",
                newName: "event_guest_decisions",
                newSchema: "corebackend");

            migrationBuilder.RenameTable(
                name: "guest_categories",
                schema: "corebackend",
                newName: "event_guest_categories",
                newSchema: "corebackend");

            migrationBuilder.RenameColumn(
                name: "guest_id",
                schema: "corebackend",
                table: "event_guest_tickets",
                newName: "event_guest_id");

            migrationBuilder.RenameColumn(
                name: "guest_id",
                schema: "corebackend",
                table: "event_guest_tags",
                newName: "event_guest_id");

            migrationBuilder.RenameColumn(
                name: "guest_id",
                schema: "corebackend",
                table: "event_guest_decisions",
                newName: "event_guest_id");

            migrationBuilder.RenameIndex(
                name: "IX_guest_decisions_guest_id_created_at",
                schema: "corebackend",
                table: "event_guest_decisions",
                newName: "IX_event_guest_decisions_event_guest_id_created_at");

            migrationBuilder.RenameIndex(
                name: "IX_guest_decisions_actor_user_id",
                schema: "corebackend",
                table: "event_guest_decisions",
                newName: "IX_event_guest_decisions_actor_user_id");

            migrationBuilder.RenameColumn(
                name: "guest_id",
                schema: "corebackend",
                table: "event_guest_categories",
                newName: "event_guest_id");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "updated_at",
                schema: "corebackend",
                table: "guests",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AlterColumn<long>(
                name: "event_id",
                schema: "corebackend",
                table: "consent_documents",
                type: "bigint",
                nullable: true,
                oldClrType: typeof(long),
                oldType: "bigint");

            migrationBuilder.AddColumn<bool>(
                name: "is_current",
                schema: "corebackend",
                table: "event_guest_tickets",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "from_status",
                schema: "corebackend",
                table: "event_guest_decisions",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "initiator_kind",
                schema: "corebackend",
                table: "event_guest_decisions",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "reason",
                schema: "corebackend",
                table: "event_guest_decisions",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "to_status",
                schema: "corebackend",
                table: "event_guest_decisions",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddPrimaryKey(
                name: "PK_event_guest_tickets",
                schema: "corebackend",
                table: "event_guest_tickets",
                column: "id");

            migrationBuilder.AddPrimaryKey(
                name: "PK_event_guest_tags",
                schema: "corebackend",
                table: "event_guest_tags",
                columns: new[] { "event_guest_id", "tag_id" });

            migrationBuilder.AddPrimaryKey(
                name: "PK_event_guest_decisions",
                schema: "corebackend",
                table: "event_guest_decisions",
                column: "id");

            migrationBuilder.AddPrimaryKey(
                name: "PK_event_guest_categories",
                schema: "corebackend",
                table: "event_guest_categories",
                column: "event_guest_id");

            migrationBuilder.CreateTable(
                name: "event_guests",
                schema: "corebackend",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    guest_id = table.Column<long>(type: "bigint", nullable: false),
                    public_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_id = table.Column<long>(type: "bigint", nullable: false),
                    group_id = table.Column<long>(type: "bigint", nullable: false),
                    parent_event_guest_id = table.Column<long>(type: "bigint", nullable: true),
                    placement_id = table.Column<long>(type: "bigint", nullable: true),
                    placement_seat_number = table.Column<int>(type: "integer", nullable: true),
                    created_by_user_id = table.Column<long>(type: "bigint", nullable: false),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false, defaultValue: "saved"),
                    meta = table.Column<string>(type: "jsonb", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    manager_approved = table.Column<bool>(type: "boolean", nullable: false),
                    invitation_token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    invitation_email = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    invitation_page_snapshot = table.Column<string>(type: "text", nullable: true),
                    invitation_ticket_snapshot = table.Column<string>(type: "text", nullable: true),
                    invitation_sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    invitation_response_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    delivery_owner_event_guest_id = table.Column<long>(type: "bigint", nullable: true),
                    ticket_sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by_user_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_event_guests", x => x.id);
                    table.ForeignKey(
                        name: "FK_event_guests_event_guests_delivery_owner_event_guest_id",
                        column: x => x.delivery_owner_event_guest_id,
                        principalSchema: "corebackend",
                        principalTable: "event_guests",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_event_guests_event_guests_parent_event_guest_id",
                        column: x => x.parent_event_guest_id,
                        principalSchema: "corebackend",
                        principalTable: "event_guests",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_event_guests_events_event_id",
                        column: x => x.event_id,
                        principalSchema: "corebackend",
                        principalTable: "events",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_event_guests_groups_group_id",
                        column: x => x.group_id,
                        principalSchema: "corebackend",
                        principalTable: "groups",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_event_guests_guests_guest_id",
                        column: x => x.guest_id,
                        principalSchema: "corebackend",
                        principalTable: "guests",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_event_guests_placements_placement_id",
                        column: x => x.placement_id,
                        principalSchema: "corebackend",
                        principalTable: "placements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_event_guests_users_created_by_user_id",
                        column: x => x.created_by_user_id,
                        principalSchema: "corebackend",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_event_guests_users_deleted_by_user_id",
                        column: x => x.deleted_by_user_id,
                        principalSchema: "corebackend",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.Sql("""
                INSERT INTO corebackend.event_guests
                SELECT (jsonb_populate_record(NULL::corebackend.event_guests,
                    to_jsonb(s) || jsonb_build_object('guest_id', s.id,
                        'parent_event_guest_id', s.parent_guest_id,
                        'delivery_owner_event_guest_id', s.delivery_owner_guest_id))).*
                FROM guest_storage_source s;
                SELECT setval(pg_get_serial_sequence('corebackend.event_guests', 'id'),
                    GREATEST(COALESCE(MAX(id), 1), 1), COUNT(*) > 0) FROM corebackend.event_guests;
                UPDATE corebackend.guests SET updated_at = created_at;
                UPDATE corebackend.event_guest_tickets SET is_current = true;
                UPDATE corebackend.event_guest_decisions SET initiator_kind =
                    CASE WHEN actor_user_id IS NOT NULL THEN 'employee' WHEN actor_name = 'Система' THEN 'system' ELSE 'guest' END;
                UPDATE corebackend.consent_documents SET event_id = NULL
                    WHERE id = (SELECT MAX(id) FROM corebackend.consent_documents);
                """);
            migrationBuilder.CreateTable(
                name: "event_guest_mail_attempts",
                schema: "corebackend",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    event_guest_id = table.Column<long>(type: "bigint", nullable: false),
                    mail_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    recipient_email = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    error_code = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    error_message = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    initiated_by_user_id = table.Column<long>(type: "bigint", nullable: true),
                    retry_of_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_event_guest_mail_attempts", x => x.id);
                    table.ForeignKey(
                        name: "FK_event_guest_mail_attempts_event_guest_mail_attempts_retry_o~",
                        column: x => x.retry_of_id,
                        principalSchema: "corebackend",
                        principalTable: "event_guest_mail_attempts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_event_guest_mail_attempts_event_guests_event_guest_id",
                        column: x => x.event_guest_id,
                        principalSchema: "corebackend",
                        principalTable: "event_guests",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_event_guest_mail_attempts_users_initiated_by_user_id",
                        column: x => x.initiated_by_user_id,
                        principalSchema: "corebackend",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "event_guest_mail_attachments",
                schema: "corebackend",
                columns: table => new
                {
                    mail_attempt_id = table.Column<long>(type: "bigint", nullable: false),
                    ticket_id = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_event_guest_mail_attachments", x => new { x.mail_attempt_id, x.ticket_id });
                    table.ForeignKey(
                        name: "FK_event_guest_mail_attachments_event_guest_mail_attempts_mail~",
                        column: x => x.mail_attempt_id,
                        principalSchema: "corebackend",
                        principalTable: "event_guest_mail_attempts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_event_guest_mail_attachments_event_guest_tickets_ticket_id",
                        column: x => x.ticket_id,
                        principalSchema: "corebackend",
                        principalTable: "event_guest_tickets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_guests_email",
                schema: "corebackend",
                table: "guests",
                column: "email");

            migrationBuilder.CreateIndex(
                name: "IX_guests_name",
                schema: "corebackend",
                table: "guests",
                column: "name");

            migrationBuilder.CreateIndex(
                name: "IX_event_guest_tickets_event_guest_id",
                schema: "corebackend",
                table: "event_guest_tickets",
                column: "event_guest_id",
                unique: true,
                filter: "is_current");

            migrationBuilder.CreateIndex(
                name: "IX_event_guest_mail_attachments_ticket_id",
                schema: "corebackend",
                table: "event_guest_mail_attachments",
                column: "ticket_id");

            migrationBuilder.CreateIndex(
                name: "IX_event_guest_mail_attempts_event_guest_id_started_at",
                schema: "corebackend",
                table: "event_guest_mail_attempts",
                columns: new[] { "event_guest_id", "started_at" });

            migrationBuilder.CreateIndex(
                name: "IX_event_guest_mail_attempts_initiated_by_user_id",
                schema: "corebackend",
                table: "event_guest_mail_attempts",
                column: "initiated_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_event_guest_mail_attempts_retry_of_id",
                schema: "corebackend",
                table: "event_guest_mail_attempts",
                column: "retry_of_id");

            migrationBuilder.CreateIndex(
                name: "IX_event_guests_created_by_user_id",
                schema: "corebackend",
                table: "event_guests",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_event_guests_deleted_by_user_id",
                schema: "corebackend",
                table: "event_guests",
                column: "deleted_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_event_guests_delivery_owner_event_guest_id",
                schema: "corebackend",
                table: "event_guests",
                column: "delivery_owner_event_guest_id");

            migrationBuilder.CreateIndex(
                name: "IX_event_guests_event_id_guest_id",
                schema: "corebackend",
                table: "event_guests",
                columns: new[] { "event_id", "guest_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_event_guests_group_id",
                schema: "corebackend",
                table: "event_guests",
                column: "group_id");

            migrationBuilder.CreateIndex(
                name: "IX_event_guests_guest_id",
                schema: "corebackend",
                table: "event_guests",
                column: "guest_id");

            migrationBuilder.CreateIndex(
                name: "IX_event_guests_invitation_token_hash",
                schema: "corebackend",
                table: "event_guests",
                column: "invitation_token_hash",
                unique: true,
                filter: "invitation_token_hash IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_event_guests_placement_id_placement_seat_number",
                schema: "corebackend",
                table: "event_guests",
                columns: new[] { "placement_id", "placement_seat_number" },
                unique: true,
                filter: "placement_id IS NOT NULL AND placement_seat_number IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_event_guests_public_id",
                schema: "corebackend",
                table: "event_guests",
                column: "public_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_guests_event_id_created_at",
                schema: "corebackend",
                table: "event_guests",
                columns: new[] { "event_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_guests_event_id_is_deleted",
                schema: "corebackend",
                table: "event_guests",
                columns: new[] { "event_id", "is_deleted" });

            migrationBuilder.CreateIndex(
                name: "IX_guests_event_id_status_created_at",
                schema: "corebackend",
                table: "event_guests",
                columns: new[] { "event_id", "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_guests_parent_guest_id",
                schema: "corebackend",
                table: "event_guests",
                column: "parent_event_guest_id");

            migrationBuilder.AddForeignKey(
                name: "FK_consent_documents_events_event_id",
                schema: "corebackend",
                table: "consent_documents",
                column: "event_id",
                principalSchema: "corebackend",
                principalTable: "events",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_event_guest_categories_categories_category_id",
                schema: "corebackend",
                table: "event_guest_categories",
                column: "category_id",
                principalSchema: "corebackend",
                principalTable: "categories",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_event_guest_categories_event_guests_event_guest_id",
                schema: "corebackend",
                table: "event_guest_categories",
                column: "event_guest_id",
                principalSchema: "corebackend",
                principalTable: "event_guests",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_event_guest_decisions_event_guests_event_guest_id",
                schema: "corebackend",
                table: "event_guest_decisions",
                column: "event_guest_id",
                principalSchema: "corebackend",
                principalTable: "event_guests",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_event_guest_decisions_users_actor_user_id",
                schema: "corebackend",
                table: "event_guest_decisions",
                column: "actor_user_id",
                principalSchema: "corebackend",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_event_guest_tags_event_guests_event_guest_id",
                schema: "corebackend",
                table: "event_guest_tags",
                column: "event_guest_id",
                principalSchema: "corebackend",
                principalTable: "event_guests",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_event_guest_tags_tags_tag_id",
                schema: "corebackend",
                table: "event_guest_tags",
                column: "tag_id",
                principalSchema: "corebackend",
                principalTable: "tags",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_event_guest_tickets_event_guests_event_guest_id",
                schema: "corebackend",
                table: "event_guest_tickets",
                column: "event_guest_id",
                principalSchema: "corebackend",
                principalTable: "event_guests",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM corebackend.event_guest_mail_attempts)
                    OR EXISTS (SELECT 1 FROM corebackend.event_guest_tickets WHERE NOT is_current) THEN
                    RAISE EXCEPTION 'Cannot downgrade guest storage while mail attempts or historical PDF versions exist';
                  END IF;
                END $$;
                CREATE TEMP TABLE guest_storage_rollback ON COMMIT DROP AS
                SELECT to_jsonb(p) || jsonb_build_object('parent_guest_id', p.parent_event_guest_id,
                    'delivery_owner_guest_id', p.delivery_owner_event_guest_id,
                    'name', g.name, 'email', g.email, 'phone', g.phone,
                    'consent_accepted_at', g.consent_accepted_at, 'consent_document_id', g.consent_document_id) AS row_data
                FROM corebackend.event_guests p JOIN corebackend.guests g ON g.id = p.guest_id;
                UPDATE corebackend.consent_documents SET event_id =
                    (SELECT MIN(event_id) FROM corebackend.event_guests)
                    WHERE event_id IS NULL;
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_consent_documents_events_event_id",
                schema: "corebackend",
                table: "consent_documents");

            migrationBuilder.DropForeignKey(
                name: "FK_event_guest_categories_categories_category_id",
                schema: "corebackend",
                table: "event_guest_categories");

            migrationBuilder.DropForeignKey(
                name: "FK_event_guest_categories_event_guests_event_guest_id",
                schema: "corebackend",
                table: "event_guest_categories");

            migrationBuilder.DropForeignKey(
                name: "FK_event_guest_decisions_event_guests_event_guest_id",
                schema: "corebackend",
                table: "event_guest_decisions");

            migrationBuilder.DropForeignKey(
                name: "FK_event_guest_decisions_users_actor_user_id",
                schema: "corebackend",
                table: "event_guest_decisions");

            migrationBuilder.DropForeignKey(
                name: "FK_event_guest_tags_event_guests_event_guest_id",
                schema: "corebackend",
                table: "event_guest_tags");

            migrationBuilder.DropForeignKey(
                name: "FK_event_guest_tags_tags_tag_id",
                schema: "corebackend",
                table: "event_guest_tags");

            migrationBuilder.DropForeignKey(
                name: "FK_event_guest_tickets_event_guests_event_guest_id",
                schema: "corebackend",
                table: "event_guest_tickets");

            migrationBuilder.DropTable(
                name: "event_guest_mail_attachments",
                schema: "corebackend");

            migrationBuilder.DropTable(
                name: "event_guest_mail_attempts",
                schema: "corebackend");

            migrationBuilder.DropTable(
                name: "event_guests",
                schema: "corebackend");

            migrationBuilder.DropIndex(
                name: "IX_guests_email",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropIndex(
                name: "IX_guests_name",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropPrimaryKey(
                name: "PK_event_guest_tickets",
                schema: "corebackend",
                table: "event_guest_tickets");

            migrationBuilder.DropIndex(
                name: "IX_event_guest_tickets_event_guest_id",
                schema: "corebackend",
                table: "event_guest_tickets");

            migrationBuilder.DropPrimaryKey(
                name: "PK_event_guest_tags",
                schema: "corebackend",
                table: "event_guest_tags");

            migrationBuilder.DropPrimaryKey(
                name: "PK_event_guest_decisions",
                schema: "corebackend",
                table: "event_guest_decisions");

            migrationBuilder.DropPrimaryKey(
                name: "PK_event_guest_categories",
                schema: "corebackend",
                table: "event_guest_categories");

            migrationBuilder.DropColumn(
                name: "updated_at",
                schema: "corebackend",
                table: "guests");

            migrationBuilder.DropColumn(
                name: "is_current",
                schema: "corebackend",
                table: "event_guest_tickets");

            migrationBuilder.DropColumn(
                name: "from_status",
                schema: "corebackend",
                table: "event_guest_decisions");

            migrationBuilder.DropColumn(
                name: "initiator_kind",
                schema: "corebackend",
                table: "event_guest_decisions");

            migrationBuilder.DropColumn(
                name: "reason",
                schema: "corebackend",
                table: "event_guest_decisions");

            migrationBuilder.DropColumn(
                name: "to_status",
                schema: "corebackend",
                table: "event_guest_decisions");

            migrationBuilder.RenameTable(
                name: "event_guest_tickets",
                schema: "corebackend",
                newName: "guest_tickets",
                newSchema: "corebackend");

            migrationBuilder.RenameTable(
                name: "event_guest_tags",
                schema: "corebackend",
                newName: "guest_tags",
                newSchema: "corebackend");

            migrationBuilder.RenameTable(
                name: "event_guest_decisions",
                schema: "corebackend",
                newName: "guest_decisions",
                newSchema: "corebackend");

            migrationBuilder.RenameTable(
                name: "event_guest_categories",
                schema: "corebackend",
                newName: "guest_categories",
                newSchema: "corebackend");

            migrationBuilder.RenameColumn(
                name: "event_guest_id",
                schema: "corebackend",
                table: "guest_tickets",
                newName: "guest_id");

            migrationBuilder.RenameColumn(
                name: "event_guest_id",
                schema: "corebackend",
                table: "guest_tags",
                newName: "guest_id");

            migrationBuilder.RenameColumn(
                name: "event_guest_id",
                schema: "corebackend",
                table: "guest_decisions",
                newName: "guest_id");

            migrationBuilder.RenameIndex(
                name: "IX_event_guest_decisions_event_guest_id_created_at",
                schema: "corebackend",
                table: "guest_decisions",
                newName: "IX_guest_decisions_guest_id_created_at");

            migrationBuilder.RenameIndex(
                name: "IX_event_guest_decisions_actor_user_id",
                schema: "corebackend",
                table: "guest_decisions",
                newName: "IX_guest_decisions_actor_user_id");

            migrationBuilder.RenameColumn(
                name: "event_guest_id",
                schema: "corebackend",
                table: "guest_categories",
                newName: "guest_id");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "approved_at",
                schema: "corebackend",
                table: "guests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "created_by_user_id",
                schema: "corebackend",
                table: "guests",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "deleted_at",
                schema: "corebackend",
                table: "guests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "deleted_by_user_id",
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

            migrationBuilder.AddColumn<long>(
                name: "event_id",
                schema: "corebackend",
                table: "guests",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "group_id",
                schema: "corebackend",
                table: "guests",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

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
                name: "is_deleted",
                schema: "corebackend",
                table: "guests",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "manager_approved",
                schema: "corebackend",
                table: "guests",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "meta",
                schema: "corebackend",
                table: "guests",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "parent_guest_id",
                schema: "corebackend",
                table: "guests",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "placement_id",
                schema: "corebackend",
                table: "guests",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "placement_seat_number",
                schema: "corebackend",
                table: "guests",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "public_id",
                schema: "corebackend",
                table: "guests",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<string>(
                name: "status",
                schema: "corebackend",
                table: "guests",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "saved");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ticket_sent_at",
                schema: "corebackend",
                table: "guests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AlterColumn<long>(
                name: "event_id",
                schema: "corebackend",
                table: "consent_documents",
                type: "bigint",
                nullable: false,
                defaultValue: 0L,
                oldClrType: typeof(long),
                oldType: "bigint",
                oldNullable: true);

            migrationBuilder.AddPrimaryKey(
                name: "PK_guest_tickets",
                schema: "corebackend",
                table: "guest_tickets",
                column: "id");

            migrationBuilder.AddPrimaryKey(
                name: "PK_guest_tags",
                schema: "corebackend",
                table: "guest_tags",
                columns: new[] { "guest_id", "tag_id" });

            migrationBuilder.AddPrimaryKey(
                name: "PK_guest_decisions",
                schema: "corebackend",
                table: "guest_decisions",
                column: "id");

            migrationBuilder.AddPrimaryKey(
                name: "PK_guest_categories",
                schema: "corebackend",
                table: "guest_categories",
                column: "guest_id");

            migrationBuilder.Sql("""
                DELETE FROM corebackend.guests;
                INSERT INTO corebackend.guests
                SELECT (jsonb_populate_record(NULL::corebackend.guests, row_data)).* FROM guest_storage_rollback;
                SELECT setval(pg_get_serial_sequence('corebackend.guests', 'id'),
                    GREATEST(COALESCE(MAX(id), 1), 1), COUNT(*) > 0) FROM corebackend.guests;
                """);
            migrationBuilder.CreateIndex(
                name: "IX_guests_created_by_user_id",
                schema: "corebackend",
                table: "guests",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_guests_deleted_by_user_id",
                schema: "corebackend",
                table: "guests",
                column: "deleted_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_guests_delivery_owner_guest_id",
                schema: "corebackend",
                table: "guests",
                column: "delivery_owner_guest_id");

            migrationBuilder.CreateIndex(
                name: "IX_guests_event_id_created_at",
                schema: "corebackend",
                table: "guests",
                columns: new[] { "event_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_guests_event_id_is_deleted",
                schema: "corebackend",
                table: "guests",
                columns: new[] { "event_id", "is_deleted" });

            migrationBuilder.CreateIndex(
                name: "IX_guests_event_id_status_created_at",
                schema: "corebackend",
                table: "guests",
                columns: new[] { "event_id", "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_guests_group_id",
                schema: "corebackend",
                table: "guests",
                column: "group_id");

            migrationBuilder.CreateIndex(
                name: "IX_guests_invitation_token_hash",
                schema: "corebackend",
                table: "guests",
                column: "invitation_token_hash",
                unique: true,
                filter: "invitation_token_hash IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_guests_parent_guest_id",
                schema: "corebackend",
                table: "guests",
                column: "parent_guest_id");

            migrationBuilder.CreateIndex(
                name: "IX_guests_placement_id_placement_seat_number",
                schema: "corebackend",
                table: "guests",
                columns: new[] { "placement_id", "placement_seat_number" },
                unique: true,
                filter: "placement_id IS NOT NULL AND placement_seat_number IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_guests_public_id",
                schema: "corebackend",
                table: "guests",
                column: "public_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_guest_tickets_guest_id",
                schema: "corebackend",
                table: "guest_tickets",
                column: "guest_id",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_consent_documents_events_event_id",
                schema: "corebackend",
                table: "consent_documents",
                column: "event_id",
                principalSchema: "corebackend",
                principalTable: "events",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_guest_categories_categories_category_id",
                schema: "corebackend",
                table: "guest_categories",
                column: "category_id",
                principalSchema: "corebackend",
                principalTable: "categories",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_guest_categories_guests_guest_id",
                schema: "corebackend",
                table: "guest_categories",
                column: "guest_id",
                principalSchema: "corebackend",
                principalTable: "guests",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_guest_decisions_guests_guest_id",
                schema: "corebackend",
                table: "guest_decisions",
                column: "guest_id",
                principalSchema: "corebackend",
                principalTable: "guests",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_guest_decisions_users_actor_user_id",
                schema: "corebackend",
                table: "guest_decisions",
                column: "actor_user_id",
                principalSchema: "corebackend",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_guest_tags_guests_guest_id",
                schema: "corebackend",
                table: "guest_tags",
                column: "guest_id",
                principalSchema: "corebackend",
                principalTable: "guests",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_guest_tags_tags_tag_id",
                schema: "corebackend",
                table: "guest_tags",
                column: "tag_id",
                principalSchema: "corebackend",
                principalTable: "tags",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_guest_tickets_guests_guest_id",
                schema: "corebackend",
                table: "guest_tickets",
                column: "guest_id",
                principalSchema: "corebackend",
                principalTable: "guests",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_guests_events_event_id",
                schema: "corebackend",
                table: "guests",
                column: "event_id",
                principalSchema: "corebackend",
                principalTable: "events",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_guests_groups_group_id",
                schema: "corebackend",
                table: "guests",
                column: "group_id",
                principalSchema: "corebackend",
                principalTable: "groups",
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

            migrationBuilder.AddForeignKey(
                name: "FK_guests_guests_parent_guest_id",
                schema: "corebackend",
                table: "guests",
                column: "parent_guest_id",
                principalSchema: "corebackend",
                principalTable: "guests",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_guests_placements_placement_id",
                schema: "corebackend",
                table: "guests",
                column: "placement_id",
                principalSchema: "corebackend",
                principalTable: "placements",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_guests_users_created_by_user_id",
                schema: "corebackend",
                table: "guests",
                column: "created_by_user_id",
                principalSchema: "corebackend",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_guests_users_deleted_by_user_id",
                schema: "corebackend",
                table: "guests",
                column: "deleted_by_user_id",
                principalSchema: "corebackend",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }
    }
}
