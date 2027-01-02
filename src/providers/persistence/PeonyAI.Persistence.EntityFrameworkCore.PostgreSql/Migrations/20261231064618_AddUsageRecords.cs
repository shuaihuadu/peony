using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PeonyAI.Persistence.EntityFrameworkCore.PostgreSql.Migrations;

/// <inheritdoc />
public partial class _20261231064618_AddUsageRecords : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "usage_records",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false, comment: "用量记录标识"),
                task_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "关联任务标识"),
                agent_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false, comment: "智能体标识"),
                model_id = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true, comment: "模型标识"),
                input_tokens = table.Column<long>(type: "bigint", nullable: true, comment: "输入 Token 数"),
                output_tokens = table.Column<long>(type: "bigint", nullable: true, comment: "输出 Token 数"),
                cached_input_tokens = table.Column<long>(type: "bigint", nullable: true, comment: "缓存命中输入 Token 数"),
                total_tokens = table.Column<long>(type: "bigint", nullable: true, comment: "总 Token 数"),
                duration_milliseconds = table.Column<long>(type: "bigint", nullable: false, comment: "耗时（毫秒）"),
                recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, comment: "记录时间")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_usage_records", x => x.id);
            },
            comment: "对话 Token 用量统计记录");

        migrationBuilder.CreateIndex(
            name: "ix_usage_records_agent_id",
            table: "usage_records",
            column: "agent_id");

        migrationBuilder.CreateIndex(
            name: "ix_usage_records_model_id",
            table: "usage_records",
            column: "model_id");

        migrationBuilder.CreateIndex(
            name: "ix_usage_records_recorded_at",
            table: "usage_records",
            column: "recorded_at");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "usage_records");
    }
}
