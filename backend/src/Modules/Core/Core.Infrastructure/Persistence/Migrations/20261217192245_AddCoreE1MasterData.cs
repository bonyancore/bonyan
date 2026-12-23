using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Core.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCoreE1MasterData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "company_settings",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    legal_name_ar = table.Column<string>(type: "text", nullable: false),
                    legal_name_en = table.Column<string>(type: "text", nullable: true),
                    trade_name = table.Column<string>(type: "text", nullable: true),
                    commercial_register_no = table.Column<string>(type: "text", nullable: true),
                    tax_registration_no = table.Column<string>(type: "text", nullable: true),
                    tax_office = table.Column<string>(type: "text", nullable: true),
                    address_ar = table.Column<string>(type: "text", nullable: true),
                    address_en = table.Column<string>(type: "text", nullable: true),
                    city = table.Column<string>(type: "text", nullable: true),
                    governorate = table.Column<string>(type: "text", nullable: true),
                    country_code = table.Column<string>(type: "text", nullable: false),
                    phone = table.Column<string>(type: "text", nullable: true),
                    email = table.Column<string>(type: "text", nullable: true),
                    website = table.Column<string>(type: "text", nullable: true),
                    logo_file_id = table.Column<Guid>(type: "uuid", nullable: true),
                    base_currency = table.Column<string>(type: "text", nullable: false),
                    default_timezone = table.Column<string>(type: "text", nullable: false),
                    default_language = table.Column<string>(type: "text", nullable: false),
                    numeral_system = table.Column<string>(type: "text", nullable: false),
                    calendar_display = table.Column<string>(type: "text", nullable: false),
                    fiscal_year_start_month = table.Column<int>(type: "integer", nullable: false),
                    weekend_days = table.Column<int[]>(type: "integer[]", nullable: false),
                    default_vat_tax_code_id = table.Column<Guid>(type: "uuid", nullable: true),
                    default_payment_terms_days = table.Column<int>(type: "integer", nullable: true),
                    party_review_required = table.Column<bool>(type: "boolean", nullable: false),
                    material_review_required = table.Column<bool>(type: "boolean", nullable: false),
                    fx_max_age_days = table.Column<int>(type: "integer", nullable: false),
                    schedule_required_for_go_live = table.Column<bool>(type: "boolean", nullable: false),
                    seed_version = table.Column<string>(type: "text", nullable: true),
                    onboarding_completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_company_settings", x => x.id);
                    table.CheckConstraint("ck_company_settings_calendar", "calendar_display IN ('gregorian','hijri')");
                    table.CheckConstraint("ck_company_settings_fiscal_start", "fiscal_year_start_month BETWEEN 1 AND 12");
                    table.CheckConstraint("ck_company_settings_fx_age", "fx_max_age_days >= 1");
                    table.CheckConstraint("ck_company_settings_numeral", "numeral_system IN ('western','arabic_indic')");
                });

            migrationBuilder.CreateTable(
                name: "currencies",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    name_ar = table.Column<string>(type: "text", nullable: false),
                    name_en = table.Column<string>(type: "text", nullable: false),
                    symbol = table.Column<string>(type: "text", nullable: true),
                    decimals = table.Column<int>(type: "integer", nullable: false),
                    is_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_currencies", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "exchange_rates",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    from_currency = table.Column<string>(type: "text", nullable: false),
                    to_currency = table.Column<string>(type: "text", nullable: false),
                    rate_type = table.Column<string>(type: "text", nullable: false),
                    rate = table.Column<decimal>(type: "numeric(18,8)", precision: 18, scale: 8, nullable: false),
                    rate_date = table.Column<DateOnly>(type: "date", nullable: false),
                    valid_to_date = table.Column<DateOnly>(type: "date", nullable: true),
                    source_kind = table.Column<string>(type: "text", nullable: false),
                    reference = table.Column<string>(type: "text", nullable: true),
                    project_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_exchange_rates", x => x.id);
                    table.CheckConstraint("ck_exchange_rates_distinct", "from_currency <> to_currency");
                    table.CheckConstraint("ck_exchange_rates_rate", "rate > 0");
                    table.CheckConstraint("ck_exchange_rates_source", "source_kind IN ('manual','import','feed','bank_quote')");
                    table.CheckConstraint("ck_exchange_rates_type", "rate_type IN ('spot','contract','budget')");
                });

            migrationBuilder.CreateTable(
                name: "fiscal_years",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    year_label = table.Column<int>(type: "integer", nullable: false),
                    start_date = table.Column<DateOnly>(type: "date", nullable: false),
                    end_date = table.Column<DateOnly>(type: "date", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_fiscal_years", x => x.id);
                    table.CheckConstraint("ck_fiscal_years_dates", "end_date >= start_date");
                    table.CheckConstraint("ck_fiscal_years_status", "status IN ('planned','current','past')");
                });

            migrationBuilder.CreateTable(
                name: "holidays",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    scope = table.Column<string>(type: "text", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: true),
                    holiday_date = table.Column<DateOnly>(type: "date", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    name_ar = table.Column<string>(type: "text", nullable: false),
                    name_en = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_holidays", x => x.id);
                    table.CheckConstraint("ck_holidays_kind", "kind IN ('holiday','working_day')");
                    table.CheckConstraint("ck_holidays_scope", "scope IN ('company','project')");
                });

            migrationBuilder.CreateTable(
                name: "tax_codes",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    name_ar = table.Column<string>(type: "text", nullable: false),
                    name_en = table.Column<string>(type: "text", nullable: false),
                    tax_type = table.Column<string>(type: "text", nullable: false),
                    applies_to = table.Column<string>(type: "text", nullable: false),
                    is_recoverable = table.Column<bool>(type: "boolean", nullable: false),
                    is_default = table.Column<bool>(type: "boolean", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tax_codes", x => x.id);
                    table.CheckConstraint("ck_tax_codes_applies_to", "applies_to IN ('purchases','sales','both')");
                    table.CheckConstraint("ck_tax_codes_type", "tax_type IN ('vat','withholding','stamp','other')");
                });

            migrationBuilder.CreateTable(
                name: "fiscal_periods",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fiscal_year_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period_no = table.Column<int>(type: "integer", nullable: false),
                    start_date = table.Column<DateOnly>(type: "date", nullable: false),
                    end_date = table.Column<DateOnly>(type: "date", nullable: false),
                    name_ar = table.Column<string>(type: "text", nullable: false),
                    name_en = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_fiscal_periods", x => x.id);
                    table.CheckConstraint("ck_fiscal_periods_dates", "end_date >= start_date");
                    table.CheckConstraint("ck_fiscal_periods_no", "period_no BETWEEN 1 AND 13");
                    table.ForeignKey(
                        name: "fk_fiscal_periods_fiscal_years_fiscal_year_id",
                        column: x => x.fiscal_year_id,
                        principalSchema: "core",
                        principalTable: "fiscal_years",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "tax_code_rates",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tax_code_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rate_percent = table.Column<decimal>(type: "numeric(9,4)", precision: 9, scale: 4, nullable: false),
                    effective_from = table.Column<DateOnly>(type: "date", nullable: false),
                    effective_to = table.Column<DateOnly>(type: "date", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tax_code_rates", x => x.id);
                    table.CheckConstraint("ck_tax_code_rates_percent", "rate_percent >= 0 AND rate_percent <= 100");
                    table.ForeignKey(
                        name: "fk_tax_code_rates_tax_codes_tax_code_id",
                        column: x => x.tax_code_id,
                        principalSchema: "core",
                        principalTable: "tax_codes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_company_settings_tenant_id",
                schema: "core",
                table: "company_settings",
                column: "tenant_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_currencies_tenant_id_code",
                schema: "core",
                table: "currencies",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_exchange_rates_tenant_id_from_currency_to_currency_rate_typ",
                schema: "core",
                table: "exchange_rates",
                columns: new[] { "tenant_id", "from_currency", "to_currency", "rate_type", "rate_date" });

            migrationBuilder.CreateIndex(
                name: "ix_fiscal_periods_fiscal_year_id",
                schema: "core",
                table: "fiscal_periods",
                column: "fiscal_year_id");

            migrationBuilder.CreateIndex(
                name: "ix_fiscal_periods_tenant_id_fiscal_year_id_period_no",
                schema: "core",
                table: "fiscal_periods",
                columns: new[] { "tenant_id", "fiscal_year_id", "period_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_fiscal_periods_tenant_id_start_date_end_date",
                schema: "core",
                table: "fiscal_periods",
                columns: new[] { "tenant_id", "start_date", "end_date" });

            migrationBuilder.CreateIndex(
                name: "ix_fiscal_years_tenant_id_year_label",
                schema: "core",
                table: "fiscal_years",
                columns: new[] { "tenant_id", "year_label" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_holidays_tenant_id_scope_project_id_holiday_date",
                schema: "core",
                table: "holidays",
                columns: new[] { "tenant_id", "scope", "project_id", "holiday_date" });

            migrationBuilder.CreateIndex(
                name: "ix_tax_code_rates_tax_code_id",
                schema: "core",
                table: "tax_code_rates",
                column: "tax_code_id");

            migrationBuilder.CreateIndex(
                name: "ix_tax_code_rates_tenant_id_tax_code_id_effective_from",
                schema: "core",
                table: "tax_code_rates",
                columns: new[] { "tenant_id", "tax_code_id", "effective_from" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_tax_codes_tenant_id_code",
                schema: "core",
                table: "tax_codes",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_tax_codes_tenant_id_tax_type_applies_to",
                schema: "core",
                table: "tax_codes",
                columns: new[] { "tenant_id", "tax_type", "applies_to" },
                unique: true,
                filter: "is_default = true");

            migrationBuilder.Sql("""
                CREATE EXTENSION IF NOT EXISTS btree_gist;

                CREATE UNIQUE INDEX IF NOT EXISTS ux_exchange_rates_key
                    ON core.exchange_rates (tenant_id, from_currency, to_currency, rate_type, rate_date, coalesce(project_id, '00000000-0000-0000-0000-000000000000'));

                CREATE UNIQUE INDEX IF NOT EXISTS ux_holidays_key
                    ON core.holidays (tenant_id, scope, coalesce(project_id, '00000000-0000-0000-0000-000000000000'), holiday_date);

                ALTER TABLE core.tax_code_rates
                    DROP CONSTRAINT IF EXISTS ex_tax_code_rates_daterange;
                ALTER TABLE core.tax_code_rates
                    ADD CONSTRAINT ex_tax_code_rates_daterange
                    EXCLUDE USING gist (
                        tenant_id WITH =,
                        tax_code_id WITH =,
                        daterange(effective_from, coalesce(effective_to, 'infinity'::date), '[]') WITH &&
                    );

                ALTER TABLE core.fiscal_years
                    DROP CONSTRAINT IF EXISTS ex_fiscal_years_daterange;
                ALTER TABLE core.fiscal_years
                    ADD CONSTRAINT ex_fiscal_years_daterange
                    EXCLUDE USING gist (
                        tenant_id WITH =,
                        daterange(start_date, end_date, '[]') WITH &&
                    );

                ALTER TABLE core.fiscal_periods
                    DROP CONSTRAINT IF EXISTS ex_fiscal_periods_daterange;
                ALTER TABLE core.fiscal_periods
                    ADD CONSTRAINT ex_fiscal_periods_daterange
                    EXCLUDE USING gist (
                        tenant_id WITH =,
                        daterange(start_date, end_date, '[]') WITH &&
                    ) WHERE (period_no <= 12);
                """);

            foreach (var table in new[]
                     {
                         "company_settings", "currencies", "tax_codes", "tax_code_rates",
                         "fiscal_years", "fiscal_periods", "exchange_rates", "holidays"
                     })
            {
                migrationBuilder.EnableTenantRowLevelSecurity("core", table);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "company_settings",
                schema: "core");

            migrationBuilder.DropTable(
                name: "currencies",
                schema: "core");

            migrationBuilder.DropTable(
                name: "exchange_rates",
                schema: "core");

            migrationBuilder.DropTable(
                name: "fiscal_periods",
                schema: "core");

            migrationBuilder.DropTable(
                name: "holidays",
                schema: "core");

            migrationBuilder.DropTable(
                name: "tax_code_rates",
                schema: "core");

            migrationBuilder.DropTable(
                name: "fiscal_years",
                schema: "core");

            migrationBuilder.DropTable(
                name: "tax_codes",
                schema: "core");
        }
    }
}
