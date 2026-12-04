using System;
using FSH.Modules.Authorization.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FileManager.Migrations.PostgreSQL.Authorization;

[DbContext(typeof(AuthorizationDbContext))]
[Migration("20261124123000_AddResourceGrantExpiration")]
public partial class AddResourceGrantExpiration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "ExpiresAt",
            schema: "authorization",
            table: "ResourceGrants",
            type: "timestamp with time zone",
            nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(
            name: "ExpiresAt",
            schema: "authorization",
            table: "ResourceGrants");
}
