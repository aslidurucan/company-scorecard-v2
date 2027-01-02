using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scorecard.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UserAccess : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "disabled_at",
                table: "users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "version",
                table: "users",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "issued_by_user_id",
                table: "invitations",
                type: "uuid",
                nullable: true);

            // Who made each pending link is only in the event log so far: the latest created or renewed event tells it, and
            // an operator's has no user (spec 0009, Req 4).
            migrationBuilder.Sql("""
                UPDATE invitations i
                SET issued_by_user_id = (
                    SELECT u.id
                    FROM (
                        SELECT e.user_id
                        FROM event_log e
                        WHERE e.type IN ('InvitationCreated', 'InvitationRenewed')
                          AND e.organization_id = i.organization_id
                          AND e.detail LIKE 'invitation=' || i.id || ' %'
                        ORDER BY e.id DESC
                        LIMIT 1) latest
                    JOIN users u ON u.id = latest.user_id AND u.organization_id = i.organization_id);
                """);

            migrationBuilder.CreateIndex(
                name: "ix_invitations_issued_by_user_id",
                table: "invitations",
                column: "issued_by_user_id");

            migrationBuilder.AddForeignKey(
                name: "FK_invitations_users_issued_by_user_id",
                table: "invitations",
                column: "issued_by_user_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The release before this one lets every user sign in, so rolling back would open a closed access: stop instead.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM users WHERE disabled_at IS NOT NULL) THEN
                        RAISE EXCEPTION 'UserAccess cannot be rolled back: disabled users exist';
                    END IF;
                END
                $$;
                """);

            // That release cannot read the two new reasons: a refresh of such a session would fail instead of answering 401.
            migrationBuilder.Sql("UPDATE sessions SET revoke_reason = 'Logout' WHERE revoke_reason IN ('RoleChanged', 'UserDisabled');");

            migrationBuilder.DropForeignKey(
                name: "FK_invitations_users_issued_by_user_id",
                table: "invitations");

            migrationBuilder.DropIndex(
                name: "ix_invitations_issued_by_user_id",
                table: "invitations");

            migrationBuilder.DropColumn(
                name: "disabled_at",
                table: "users");

            migrationBuilder.DropColumn(
                name: "version",
                table: "users");

            migrationBuilder.DropColumn(
                name: "issued_by_user_id",
                table: "invitations");
        }
    }
}
