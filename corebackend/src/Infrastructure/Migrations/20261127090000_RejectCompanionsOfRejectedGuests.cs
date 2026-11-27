using Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Infrastructure.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261127090000_RejectCompanionsOfRejectedGuests")]
public sealed class RejectCompanionsOfRejectedGuests : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            WITH rejected AS (
                UPDATE corebackend.guests AS companion
                SET status = 'rejected'
                FROM corebackend.guests AS parent
                WHERE companion.parent_guest_id = parent.id
                    AND parent.status = 'rejected'
                    AND companion.status <> 'rejected'
                    AND NOT companion.is_deleted
                RETURNING companion.id, companion.event_id, companion.name
            ), decisions AS (
                INSERT INTO corebackend.guest_decisions (guest_id, actor_name, action, created_at)
                SELECT id, 'Система', 'rejected', now()
                FROM rejected
                RETURNING id
            )
            INSERT INTO corebackend.event_logs
                (event_id, actor_name, action, entity_type, entity_id, title, description, created_at)
            SELECT event_id, 'Система', 'rejected', 'Guest', id,
                'Сопровождающий отклонён вслед за основным гостем',
                'Автоматическое применение правила отклонения. Гость: ' || name, now()
            FROM rejected;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The correction remains recorded in guest decisions and event logs.
    }
}
