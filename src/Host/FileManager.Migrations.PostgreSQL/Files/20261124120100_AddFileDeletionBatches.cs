using System;
using FSH.Modules.Files.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FileManager.Migrations.PostgreSQL.Files;

[DbContext(typeof(FilesDbContext))]
[Migration("20261124120100_AddFileDeletionBatches")]
public partial class AddFileDeletionBatches : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<Guid>(
            name: "DeletionId",
            schema: "files",
            table: "FileAssets",
            type: "uuid",
            nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(
            name: "DeletionId",
            schema: "files",
            table: "FileAssets");
}
