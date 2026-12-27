using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scorecard.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class QuoteOutcomeJobs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "closed_at",
                table: "quotes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "closing_note",
                table: "quotes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "loss_reason",
                table: "quotes",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "jobs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    quote_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "text", nullable: false),
                    contract_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    distribution = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_jobs", x => x.id);
                    table.CheckConstraint("ck_jobs_contract_amount_positive", "contract_amount > 0");
                    table.ForeignKey(
                        name: "FK_jobs_customers_customer_id",
                        column: x => x.customer_id,
                        principalTable: "customers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_jobs_organizations_organization_id",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_jobs_quotes_quote_id",
                        column: x => x.quote_id,
                        principalTable: "quotes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_jobs_users_owner_id",
                        column: x => x.owner_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "revenue_lines",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    job_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period = table.Column<DateOnly>(type: "date", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    status = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_revenue_lines", x => x.id);
                    table.CheckConstraint("ck_revenue_lines_amount_positive", "amount > 0");
                    table.CheckConstraint("ck_revenue_lines_period_first_day", "EXTRACT(DAY FROM period) = 1");
                    table.ForeignKey(
                        name: "FK_revenue_lines_jobs_job_id",
                        column: x => x.job_id,
                        principalTable: "jobs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_revenue_lines_organizations_organization_id",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_quotes_organization_id_closed_at",
                table: "quotes",
                columns: new[] { "organization_id", "closed_at" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_quotes_closed_at",
                table: "quotes",
                sql: "(closed_at IS NOT NULL) = (status IN ('KAZANILDI', 'KAYBEDILDI', 'VAZGECILDI'))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_quotes_loss_reason",
                table: "quotes",
                sql: "(loss_reason IS NOT NULL) = (status = 'KAYBEDILDI')");

            migrationBuilder.CreateIndex(
                name: "IX_jobs_customer_id",
                table: "jobs",
                column: "customer_id");

            migrationBuilder.CreateIndex(
                name: "IX_jobs_owner_id",
                table: "jobs",
                column: "owner_id");

            migrationBuilder.CreateIndex(
                name: "ux_jobs_organization_id_sequence",
                table: "jobs",
                columns: new[] { "organization_id", "sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_jobs_quote_id",
                table: "jobs",
                column: "quote_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_revenue_lines_job_id",
                table: "revenue_lines",
                column: "job_id");

            migrationBuilder.CreateIndex(
                name: "IX_revenue_lines_organization_id",
                table: "revenue_lines",
                column: "organization_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Before this release a closed quote cannot be read, so rolling back would lose it: stop instead (plan 0006, Risks 4).
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM quotes WHERE closed_at IS NOT NULL) THEN
                        RAISE EXCEPTION 'QuoteOutcomeJobs cannot be rolled back: closed quotes exist';
                    END IF;
                END
                $$;
                """);

            migrationBuilder.DropTable(
                name: "revenue_lines");

            migrationBuilder.DropTable(
                name: "jobs");

            migrationBuilder.DropIndex(
                name: "ix_quotes_organization_id_closed_at",
                table: "quotes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_quotes_closed_at",
                table: "quotes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_quotes_loss_reason",
                table: "quotes");

            migrationBuilder.DropColumn(
                name: "closed_at",
                table: "quotes");

            migrationBuilder.DropColumn(
                name: "closing_note",
                table: "quotes");

            migrationBuilder.DropColumn(
                name: "loss_reason",
                table: "quotes");
        }
    }
}
