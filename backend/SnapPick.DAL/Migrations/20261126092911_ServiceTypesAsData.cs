using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SnapPick.DAL.Migrations
{
    /// <inheritdoc />
    public partial class ServiceTypesAsData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Service types become rows admins manage. Each keeps the pricing strategy it used (pricing_model)
            // and gets a label code; every existing shipment is linked to its service type row, so no history is lost.
            migrationBuilder.DropIndex(
                name: "ix_pricing_rules_service_type",
                table: "pricing_rules");

            migrationBuilder.RenameColumn(
                name: "service_type",
                table: "pricing_rules",
                newName: "pricing_model");

            migrationBuilder.AddColumn<string>(
                name: "code",
                table: "pricing_rules",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.Sql("""
                UPDATE pricing_rules SET code = CASE pricing_model
                    WHEN 'Standard' THEN 'STD' WHEN 'Express' THEN 'EXP' WHEN 'Economy' THEN 'ECO' WHEN 'ReturnShipment' THEN 'RET'
                    ELSE upper(left(pricing_model, 3)) || pricing_rule_id END;
                """);

            migrationBuilder.AddColumn<int>(
                name: "pricing_rule_id",
                table: "parcels",
                type: "integer",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE parcels p SET pricing_rule_id = r.pricing_rule_id
                FROM pricing_rules r WHERE r.pricing_model = p.service_type;
                """);

            migrationBuilder.AlterColumn<int>(
                name: "pricing_rule_id",
                table: "parcels",
                type: "integer",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);

            migrationBuilder.DropColumn(
                name: "service_type",
                table: "parcels");

            migrationBuilder.AddColumn<bool>(
                name: "is_active",
                table: "parcel_sizes",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.CreateIndex(
                name: "ix_pricing_rules_code",
                table: "pricing_rules",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_parcels_pricing_rule_id",
                table: "parcels",
                column: "pricing_rule_id");

            migrationBuilder.AddForeignKey(
                name: "fk_parcels_pricing_rules_pricing_rule_id",
                table: "parcels",
                column: "pricing_rule_id",
                principalTable: "pricing_rules",
                principalColumn: "pricing_rule_id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Copy each shipment's service type back before the link is removed.
            migrationBuilder.AddColumn<string>(
                name: "service_type",
                table: "parcels",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.Sql("""
                UPDATE parcels p SET service_type = r.pricing_model
                FROM pricing_rules r WHERE r.pricing_rule_id = p.pricing_rule_id;
                """);

            migrationBuilder.DropForeignKey(
                name: "fk_parcels_pricing_rules_pricing_rule_id",
                table: "parcels");

            migrationBuilder.DropIndex(
                name: "ix_pricing_rules_code",
                table: "pricing_rules");

            migrationBuilder.DropIndex(
                name: "ix_parcels_pricing_rule_id",
                table: "parcels");

            migrationBuilder.DropColumn(
                name: "code",
                table: "pricing_rules");

            migrationBuilder.DropColumn(
                name: "pricing_rule_id",
                table: "parcels");

            migrationBuilder.DropColumn(
                name: "is_active",
                table: "parcel_sizes");

            migrationBuilder.RenameColumn(
                name: "pricing_model",
                table: "pricing_rules",
                newName: "service_type");

            migrationBuilder.CreateIndex(
                name: "ix_pricing_rules_service_type",
                table: "pricing_rules",
                column: "service_type",
                unique: true);
        }
    }
}
