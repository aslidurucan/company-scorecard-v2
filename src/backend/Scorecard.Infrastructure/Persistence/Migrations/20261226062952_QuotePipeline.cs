using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scorecard.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class QuotePipeline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "ip",
                table: "event_log",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.CreateTable(
                name: "customers",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "text", nullable: false),
                    normalized_title = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_customers", x => x.id);
                    table.ForeignKey(
                        name: "FK_customers_organizations_organization_id",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "quotes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    year = table.Column<int>(type: "integer", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    current_revision = table.Column<int>(type: "integer", nullable: false),
                    opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_quotes", x => x.id);
                    table.ForeignKey(
                        name: "FK_quotes_customers_customer_id",
                        column: x => x.customer_id,
                        principalTable: "customers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_quotes_organizations_organization_id",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_quotes_users_owner_id",
                        column: x => x.owner_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "quote_revisions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quote_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    valid_until = table.Column<DateOnly>(type: "date", nullable: false),
                    note = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_quote_revisions", x => x.id);
                    table.CheckConstraint("ck_quote_revisions_amount_positive", "amount > 0");
                    table.ForeignKey(
                        name: "FK_quote_revisions_organizations_organization_id",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_quote_revisions_quotes_quote_id",
                        column: x => x.quote_id,
                        principalTable: "quotes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_customers_organization_id_normalized_title",
                table: "customers",
                columns: new[] { "organization_id", "normalized_title" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_quote_revisions_organization_id",
                table: "quote_revisions",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "ux_quote_revisions_quote_id_number",
                table: "quote_revisions",
                columns: new[] { "quote_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_quotes_customer_id",
                table: "quotes",
                column: "customer_id");

            migrationBuilder.CreateIndex(
                name: "ix_quotes_owner_id",
                table: "quotes",
                column: "owner_id");

            migrationBuilder.CreateIndex(
                name: "ux_quotes_organization_id_year_sequence",
                table: "quotes",
                columns: new[] { "organization_id", "year", "sequence" },
                unique: true);

            // BR-3 (spec 0004, AC-8 and AC-9): a revision is never deleted, and changes only while its quote is a
            // draft. Row triggers do not fire on TRUNCATE, so a statement trigger rejects that too.
            migrationBuilder.Sql("""
                CREATE FUNCTION quote_revisions_guard() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'UPDATE'
                        AND NEW.id = OLD.id AND NEW.quote_id = OLD.quote_id AND NEW.number = OLD.number
                        AND NEW.organization_id = OLD.organization_id
                        AND EXISTS (SELECT 1 FROM quotes WHERE id = OLD.quote_id AND status = 'TASLAK')
                    THEN
                        RETURN NEW;
                    END IF;
                    RAISE EXCEPTION 'quote_revisions is append-only (BR-3): % is not allowed', TG_OP;
                END
                $$;
                CREATE TRIGGER quote_revisions_no_update_delete BEFORE UPDATE OR DELETE ON quote_revisions
                    FOR EACH ROW EXECUTE FUNCTION quote_revisions_guard();
                CREATE TRIGGER quote_revisions_no_truncate BEFORE TRUNCATE ON quote_revisions
                    FOR EACH STATEMENT EXECUTE FUNCTION quote_revisions_guard();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "quote_revisions");

            migrationBuilder.Sql("DROP FUNCTION quote_revisions_guard();");

            migrationBuilder.DropTable(
                name: "quotes");

            migrationBuilder.DropTable(
                name: "customers");

            migrationBuilder.AlterColumn<string>(
                name: "ip",
                table: "event_log",
                type: "text",
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);
        }
    }
}
