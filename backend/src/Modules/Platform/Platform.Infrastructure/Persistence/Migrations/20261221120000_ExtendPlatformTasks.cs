using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// PLT-220 follow-up: stores mention ids on task comments and seeds the task comment
    /// notification templates used for watcher notifications. Additive and forward-only.
    /// </summary>
    [DbContext(typeof(PlatformDbContext))]
    [Migration("20261221120000_ExtendPlatformTasks")]
    public partial class ExtendPlatformTasks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                ALTER TABLE platform.task_comments
                    ADD COLUMN IF NOT EXISTS mentioned_user_ids uuid[] NULL;

                INSERT INTO platform.notification_templates
                    (id, tenant_id, code, locale, channel, version, status, subject, body, category, is_mandatory)
                VALUES
                    (gen_random_uuid(), NULL, 'task.comment.created', 'en', 'in_app', 1, 'active',
                     'New task comment',
                     'A new comment was added to task {{taskNumber}}.',
                     'task', false),
                    (gen_random_uuid(), NULL, 'task.comment.created', 'ar', 'in_app', 1, 'active',
                     'تعليق جديد على مهمة',
                     'تمت إضافة تعليق جديد على المهمة {{taskNumber}}.',
                     'task', false)
                ON CONFLICT DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM platform.notification_templates
                WHERE tenant_id IS NULL AND code = 'task.comment.created';

                ALTER TABLE platform.task_comments
                    DROP COLUMN IF EXISTS mentioned_user_ids;
                """);
        }
    }
}
