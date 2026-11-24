using System;
using FSH.Modules.Authorization.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FileManager.Migrations.PostgreSQL.Authorization;

[DbContext(typeof(AuthorizationDbContext))]
[Migration("20261124120000_AddTrashLifecycle")]
public partial class AddTrashLifecycle : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "IsDeleted", schema: "authorization", table: "Folders", type: "boolean", nullable: false, defaultValue: false);
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "DeletedOnUtc", schema: "authorization", table: "Folders", type: "timestamp with time zone", nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "DeletedBy", schema: "authorization", table: "Folders", type: "character varying(64)", maxLength: 64, nullable: true);
        migrationBuilder.AddColumn<Guid>(
            name: "DeletionId", schema: "authorization", table: "Folders", type: "uuid", nullable: true);

        migrationBuilder.CreateTable(
            name: "OrganizationTrashRetentions",
            schema: "authorization",
            columns: table => new
            {
                OrganizationId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                RetentionDays = table.Column<int>(type: "integer", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                UpdatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                TenantId = table.Column<string>(type: "text", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OrganizationTrashRetentions", x => x.OrganizationId);
                table.CheckConstraint("CK_OrganizationTrashRetentions_Days", "\"RetentionDays\" >= 1 AND \"RetentionDays\" <= 3650");
            });
        migrationBuilder.CreateIndex(
            name: "IX_OrganizationTrashRetentions_OrganizationId_RetentionDays",
            schema: "authorization",
            table: "OrganizationTrashRetentions",
            columns: new[] { "OrganizationId", "RetentionDays" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "OrganizationTrashRetentions", schema: "authorization");
        migrationBuilder.DropColumn(name: "DeletionId", schema: "authorization", table: "Folders");
        migrationBuilder.DropColumn(name: "DeletedBy", schema: "authorization", table: "Folders");
        migrationBuilder.DropColumn(name: "DeletedOnUtc", schema: "authorization", table: "Folders");
        migrationBuilder.DropColumn(name: "IsDeleted", schema: "authorization", table: "Folders");
    }
}
