using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PeonyAI.Persistence.EntityFrameworkCore.PostgreSql.Migrations;

/// <inheritdoc />
public partial class _20261231110540_AddMessagingChannels : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "notification_channel_ids_json",
            table: "schedules",
            type: "text",
            nullable: true,
            comment: "通知消息通道标识列表 JSON");

        migrationBuilder.AddColumn<int>(
            name: "notify_on",
            table: "schedules",
            type: "integer",
            nullable: false,
            defaultValue: 0,
            comment: "通知触发条件");

        migrationBuilder.CreateTable(
            name: "channels",
            columns: table => new
            {
                id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false, comment: "通道标识"),
                provider_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false, comment: "通道提供方类型"),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, comment: "通道名称"),
                enabled = table.Column<bool>(type: "boolean", nullable: false, comment: "是否启用"),
                enable_bidirectional = table.Column<bool>(type: "boolean", nullable: false, comment: "是否启用双向操控"),
                default_agent_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true, comment: "默认智能体标识"),
                default_folder_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "默认工作目录标识"),
                execution_mode = table.Column<int>(type: "integer", nullable: false, comment: "默认协作模式"),
                allowed_user_ids_json = table.Column<string>(type: "text", nullable: false, comment: "允许的用户白名单 JSON"),
                options_json = table.Column<string>(type: "text", nullable: true, comment: "非敏感扩展选项 JSON"),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, comment: "更新时间")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_channels", x => x.id);
            },
            comment: "消息通道配置");

        migrationBuilder.CreateTable(
            name: "channel_bindings",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false, comment: "绑定标识"),
                channel_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false, comment: "所属通道标识"),
                external_chat_id = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false, comment: "外部会话标识"),
                external_thread_id = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false, comment: "外部线程标识"),
                task_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "关联任务标识"),
                agent_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false, comment: "当前智能体标识"),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, comment: "更新时间")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_channel_bindings", x => x.id);
                table.ForeignKey(
                    name: "fk_channel_bindings_channels_channel_id",
                    column: x => x.channel_id,
                    principalTable: "channels",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            },
            comment: "消息通道会话绑定");

        migrationBuilder.CreateIndex(
            name: "ix_channel_bindings_channel_id_external_chat_id_external_threa",
            table: "channel_bindings",
            columns: new[] { "channel_id", "external_chat_id", "external_thread_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_channels_provider_type",
            table: "channels",
            column: "provider_type");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "channel_bindings");

        migrationBuilder.DropTable(
            name: "channels");

        migrationBuilder.DropColumn(
            name: "notification_channel_ids_json",
            table: "schedules");

        migrationBuilder.DropColumn(
            name: "notify_on",
            table: "schedules");
    }
}
