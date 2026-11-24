using System;
using FSH.Modules.Authorization.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FileManager.Migrations.PostgreSQL.Authorization;

[DbContext(typeof(AuthorizationDbContext))]
[Migration("20261124010000_AddOrganizationalUnits")]
public partial class AddOrganizationalUnits : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "OrganizationalUnits",
            schema: "authorization",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                OrganizationId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                Type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                ParentId = table.Column<Guid>(type: "uuid", nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                TenantId = table.Column<string>(type: "text", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OrganizationalUnits", x => x.Id);
                table.UniqueConstraint("AK_OrganizationalUnits_OrganizationId_Id", x => new { x.OrganizationId, x.Id });
                table.ForeignKey(
                    name: "FK_OrganizationalUnits_OrganizationalUnits_OrganizationId_ParentId",
                    columns: x => new { x.OrganizationId, x.ParentId },
                    principalSchema: "authorization",
                    principalTable: "OrganizationalUnits",
                    principalColumns: new[] { "OrganizationId", "Id" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "OrganizationalUnitMembers",
            schema: "authorization",
            columns: table => new
            {
                UnitId = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                OrganizationId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                TenantId = table.Column<string>(type: "text", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OrganizationalUnitMembers", x => new { x.UnitId, x.UserId });
                table.ForeignKey(
                    name: "FK_OrganizationalUnitMembers_OrganizationalUnits_OrganizationId_UnitId",
                    columns: x => new { x.OrganizationId, x.UnitId },
                    principalSchema: "authorization",
                    principalTable: "OrganizationalUnits",
                    principalColumns: new[] { "OrganizationId", "Id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_OrganizationalUnits_Parent",
            schema: "authorization",
            table: "OrganizationalUnits",
            columns: new[] { "ParentId", "Id" });
        migrationBuilder.CreateIndex(
            name: "IX_OrganizationalUnitMembers_User",
            schema: "authorization",
            table: "OrganizationalUnitMembers",
            columns: new[] { "OrganizationId", "UserId", "UnitId" });
        migrationBuilder.CreateIndex(
            name: "IX_OrganizationalUnits_OrganizationId_ParentId",
            schema: "authorization",
            table: "OrganizationalUnits",
            columns: new[] { "OrganizationId", "ParentId" });
        migrationBuilder.CreateIndex(
            name: "IX_OrganizationalUnitMembers_OrganizationId_UnitId",
            schema: "authorization",
            table: "OrganizationalUnitMembers",
            columns: new[] { "OrganizationId", "UnitId" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "OrganizationalUnitMembers", schema: "authorization");
        migrationBuilder.DropTable(name: "OrganizationalUnits", schema: "authorization");
    }
}
