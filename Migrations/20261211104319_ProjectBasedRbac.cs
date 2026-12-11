using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace manna_backend.Migrations
{
    /// <inheritdoc />
    public partial class ProjectBasedRbac : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ActivityLogs_Users_UserId",
                table: "ActivityLogs");

            migrationBuilder.DropForeignKey(
                name: "FK_TaskAssignments_Users_UserId",
                table: "TaskAssignments");

            migrationBuilder.DropForeignKey(
                name: "FK_TaskComments_Users_UserId",
                table: "TaskComments");

            migrationBuilder.DropForeignKey(
                name: "FK_Tasks_Users_CreatedByUserId",
                table: "Tasks");

            migrationBuilder.DropForeignKey(
                name: "FK_TaskStatusHistories_Users_ChangedByUserId",
                table: "TaskStatusHistories");

            // Preserve the legacy global role assignments before the old RBAC
            // tables are removed. The archive is intentionally left in place so
            // role history survives both the upgrade and a later rollback.
            migrationBuilder.CreateTable(
                name: "LegacyUserRoleArchive",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    RoleId = table.Column<Guid>(type: "uuid", nullable: false),
                    RoleName = table.Column<string>(type: "text", nullable: true),
                    RoleDescription = table.Column<string>(type: "text", nullable: true),
                    AssignedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ArchivedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LegacyUserRoleArchive", x => x.Id);
                });

            migrationBuilder.Sql(
                """
                INSERT INTO "LegacyUserRoleArchive" ("Id", "UserId", "RoleId", "RoleName", "RoleDescription", "AssignedAt", "ArchivedAt")
                SELECT gen_random_uuid(), ur."UserId", ur."RoleId", r."Name", r."Description", ur."AssignedAt", now()
                FROM "UserRoles" AS ur
                LEFT JOIN "Roles" AS r ON r."Id" = ur."RoleId";
                """);

            migrationBuilder.DropTable(
                name: "UserRoles");

            migrationBuilder.DropTable(
                name: "Roles");

            migrationBuilder.AlterColumn<string>(
                name: "FullName",
                table: "Users",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AlterColumn<string>(
                name: "Email",
                table: "Users",
                type: "character varying(320)",
                maxLength: 320,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AlterColumn<string>(
                name: "OldStatus",
                table: "TaskStatusHistories",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AlterColumn<string>(
                name: "NewStatus",
                table: "TaskStatusHistories",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AlterColumn<string>(
                name: "Title",
                table: "Tasks",
                type: "character varying(300)",
                maxLength: 300,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AlterColumn<string>(
                name: "Status",
                table: "Tasks",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AlterColumn<string>(
                name: "Description",
                table: "Tasks",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CompletedAt",
                table: "Tasks",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ProjectId",
                table: "Tasks",
                type: "uuid",
                nullable: true);

            // Normalise every legacy task status to the new TaskItemStatus
            // values before the check constraint is applied. Unknown/blank
            // values fall back to Pending so the upgrade cannot fail.
            migrationBuilder.Sql(
                """
                UPDATE "Tasks"
                SET "Status" = CASE "Status"
                    WHEN 'Todo' THEN 'Pending'
                    WHEN 'Done' THEN 'Completed'
                    WHEN 'In Progress' THEN 'InProgress'
                    WHEN 'InProgress' THEN 'InProgress'
                    WHEN 'For Review' THEN 'ForReview'
                    WHEN 'ForReview' THEN 'ForReview'
                    WHEN 'Blocked' THEN 'Blocked'
                    WHEN 'Completed' THEN 'Completed'
                    WHEN 'Cancelled' THEN 'Cancelled'
                    WHEN 'Canceled' THEN 'Cancelled'
                    ELSE 'Pending'
                END;

                UPDATE "Tasks"
                SET "CompletedAt" = COALESCE("CompletedAt", "UpdatedAt", "CreatedAt")
                WHERE "Status" = 'Completed' AND "CompletedAt" IS NULL;
                """);

            migrationBuilder.Sql(
                """
                UPDATE "TaskStatusHistories"
                SET "OldStatus" = CASE "OldStatus"
                        WHEN 'Todo' THEN 'Pending'
                        WHEN 'Done' THEN 'Completed'
                        WHEN 'In Progress' THEN 'InProgress'
                        WHEN 'InProgress' THEN 'InProgress'
                        WHEN 'For Review' THEN 'ForReview'
                        WHEN 'ForReview' THEN 'ForReview'
                        WHEN 'Blocked' THEN 'Blocked'
                        WHEN 'Completed' THEN 'Completed'
                        WHEN 'Cancelled' THEN 'Cancelled'
                        WHEN 'Canceled' THEN 'Cancelled'
                        ELSE 'Pending'
                    END,
                    "NewStatus" = CASE "NewStatus"
                        WHEN 'Todo' THEN 'Pending'
                        WHEN 'Done' THEN 'Completed'
                        WHEN 'In Progress' THEN 'InProgress'
                        WHEN 'InProgress' THEN 'InProgress'
                        WHEN 'For Review' THEN 'ForReview'
                        WHEN 'ForReview' THEN 'ForReview'
                        WHEN 'Blocked' THEN 'Blocked'
                        WHEN 'Completed' THEN 'Completed'
                        WHEN 'Cancelled' THEN 'Cancelled'
                        WHEN 'Canceled' THEN 'Cancelled'
                        ELSE 'Pending'
                    END;
                """);

            migrationBuilder.AlterColumn<string>(
                name: "Content",
                table: "TaskComments",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AddColumn<Guid>(
                name: "AssignedById",
                table: "TaskAssignments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "EndedAt",
                table: "TaskAssignments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Responsibility",
                table: "TaskAssignments",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Status",
                table: "TaskAssignments",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Pending");

            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedAt",
                table: "TaskAssignments",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            // Legacy assignments had no status/updated timestamp. Seed them
            // from their task and treat the earliest row as the active one;
            // duplicates are closed so the filtered unique index can be built.
            migrationBuilder.Sql(
                """
                UPDATE "TaskAssignments" AS a
                SET "Status" = CASE t."Status"
                        WHEN 'Pending' THEN 'Pending'
                        WHEN 'InProgress' THEN 'InProgress'
                        WHEN 'ForReview' THEN 'ForReview'
                        WHEN 'Blocked' THEN 'Blocked'
                        WHEN 'Completed' THEN 'Completed'
                        WHEN 'Cancelled' THEN 'Cancelled'
                        ELSE 'Pending'
                    END,
                    "UpdatedAt" = a."AssignedAt",
                    "AssignedById" = COALESCE(a."AssignedById", t."CreatedByUserId")
                FROM "Tasks" AS t
                WHERE a."TaskItemId" = t."Id";

                WITH ranked AS (
                    SELECT "Id",
                           ROW_NUMBER() OVER (
                               PARTITION BY "TaskItemId", "UserId"
                               ORDER BY "AssignedAt", "Id") AS rn
                    FROM "TaskAssignments"
                    WHERE "EndedAt" IS NULL
                )
                UPDATE "TaskAssignments" AS a
                SET "EndedAt" = COALESCE(a."AssignedAt", now()),
                    "UpdatedAt" = now()
                FROM ranked AS r
                WHERE a."Id" = r."Id" AND r.rn > 1;
                """);

            migrationBuilder.AlterColumn<string>(
                name: "Title",
                table: "Notifications",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AlterColumn<string>(
                name: "Message",
                table: "Notifications",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ProjectId",
                table: "Notifications",
                type: "uuid",
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Details",
                table: "ActivityLogs",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Action",
                table: "ActivityLogs",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AddColumn<Guid>(
                name: "ProjectId",
                table: "ActivityLogs",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Projects",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    IsArchived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Projects", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Projects_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ProjectInvitations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    InvitedById = table.Column<Guid>(type: "uuid", nullable: false),
                    Email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    Role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    TokenHash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AcceptedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProjectInvitations", x => x.Id);
                    table.CheckConstraint("CK_ProjectInvitations_Role", "\"Role\" IN ('Manager', 'Member')");
                    table.CheckConstraint("CK_ProjectInvitations_Status", "\"Status\" IN ('Pending', 'Accepted', 'Declined', 'Expired', 'Revoked')");
                    table.ForeignKey(
                        name: "FK_ProjectInvitations_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ProjectInvitations_Users_InvitedById",
                        column: x => x.InvitedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ProjectMembers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    JoinedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    RemovedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProjectMembers", x => x.Id);
                    table.CheckConstraint("CK_ProjectMembers_Role", "\"Role\" IN ('Admin', 'Manager', 'Member')");
                    table.ForeignKey(
                        name: "FK_ProjectMembers_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ProjectMembers_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            // Legacy tasks did not belong to a project. Move them into a
            // generated project owned by the earliest task creator (falling
            // back to the earliest user) and make that user the Admin. Other
            // users referenced by the task history become active Members so
            // existing assignments remain valid.
            migrationBuilder.Sql(
                """
                DO $$
                DECLARE
                    v_project_id uuid;
                    v_owner_id uuid;
                    v_legacy_task_count bigint;
                BEGIN
                    SELECT count(*) INTO v_legacy_task_count
                    FROM "Tasks"
                    WHERE "ProjectId" IS NULL;

                    IF v_legacy_task_count > 0 THEN
                        SELECT "CreatedByUserId" INTO v_owner_id
                        FROM "Tasks"
                        WHERE "ProjectId" IS NULL AND "CreatedByUserId" IS NOT NULL
                        ORDER BY "CreatedAt", "Id"
                        LIMIT 1;

                        IF v_owner_id IS NULL THEN
                            SELECT "Id" INTO v_owner_id
                            FROM "Users"
                            ORDER BY "CreatedAt", "Id"
                            LIMIT 1;
                        END IF;

                        IF v_owner_id IS NULL THEN
                            RAISE EXCEPTION 'Cannot migrate % legacy task(s): no user exists to own the migrated project', v_legacy_task_count;
                        END IF;

                        INSERT INTO "Projects" ("Id", "Name", "Description", "CreatedById", "CreatedAt", "UpdatedAt", "IsArchived")
                        VALUES (gen_random_uuid(), 'Migrated Tasks', 'Created automatically to hold tasks that predate projects.', v_owner_id, now(), now(), false)
                        RETURNING "Id" INTO v_project_id;

                        INSERT INTO "ProjectMembers" ("Id", "ProjectId", "UserId", "Role", "JoinedAt", "IsActive", "RemovedAt", "CreatedAt", "UpdatedAt")
                        VALUES (gen_random_uuid(), v_project_id, v_owner_id, 'Admin', now(), true, NULL, now(), now());

                        UPDATE "Tasks"
                        SET "ProjectId" = v_project_id
                        WHERE "ProjectId" IS NULL;

                        INSERT INTO "ProjectMembers" ("Id", "ProjectId", "UserId", "Role", "JoinedAt", "IsActive", "RemovedAt", "CreatedAt", "UpdatedAt")
                        SELECT gen_random_uuid(), v_project_id, u.user_id, 'Member', now(), true, NULL, now(), now()
                        FROM (
                            SELECT "CreatedByUserId" AS user_id FROM "Tasks"
                            WHERE "ProjectId" = v_project_id AND "CreatedByUserId" IS NOT NULL
                            UNION
                            SELECT a."UserId" FROM "TaskAssignments" a
                            JOIN "Tasks" t ON t."Id" = a."TaskItemId"
                            WHERE t."ProjectId" = v_project_id
                            UNION
                            SELECT c."UserId" FROM "TaskComments" c
                            JOIN "Tasks" t ON t."Id" = c."TaskItemId"
                            WHERE t."ProjectId" = v_project_id
                            UNION
                            SELECT h."ChangedByUserId" FROM "TaskStatusHistories" h
                            JOIN "Tasks" t ON t."Id" = h."TaskItemId"
                            WHERE t."ProjectId" = v_project_id AND h."ChangedByUserId" IS NOT NULL
                        ) AS u
                        WHERE u.user_id <> v_owner_id
                          AND NOT EXISTS (
                              SELECT 1 FROM "ProjectMembers" pm
                              WHERE pm."ProjectId" = v_project_id AND pm."UserId" = u.user_id);
                    END IF;
                END $$;
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "ProjectId",
                table: "Tasks",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Tasks_ProjectId",
                table: "Tasks",
                column: "ProjectId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Tasks_Status",
                table: "Tasks",
                sql: "\"Status\" IN ('Pending', 'InProgress', 'ForReview', 'Blocked', 'Completed', 'Cancelled')");

            migrationBuilder.CreateIndex(
                name: "IX_TaskAssignments_Active_Task_User",
                table: "TaskAssignments",
                columns: new[] { "TaskItemId", "UserId" },
                unique: true,
                filter: "\"EndedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_TaskAssignments_AssignedById",
                table: "TaskAssignments",
                column: "AssignedById");

            migrationBuilder.AddCheckConstraint(
                name: "CK_TaskAssignments_Status",
                table: "TaskAssignments",
                sql: "\"Status\" IN ('Pending', 'InProgress', 'ForReview', 'Blocked', 'Completed', 'Cancelled')");

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_ProjectId",
                table: "Notifications",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_ActivityLogs_ProjectId",
                table: "ActivityLogs",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectInvitations_InvitedById",
                table: "ProjectInvitations",
                column: "InvitedById");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectInvitations_Pending_Project_Email",
                table: "ProjectInvitations",
                columns: new[] { "ProjectId", "Email" },
                unique: true,
                filter: "\"Status\" = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectInvitations_TokenHash",
                table: "ProjectInvitations",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProjectMembers_ProjectId_UserId",
                table: "ProjectMembers",
                columns: new[] { "ProjectId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProjectMembers_UserId_IsActive",
                table: "ProjectMembers",
                columns: new[] { "UserId", "IsActive" });

            migrationBuilder.CreateIndex(
                name: "IX_Projects_CreatedById",
                table: "Projects",
                column: "CreatedById");

            migrationBuilder.AddForeignKey(
                name: "FK_ActivityLogs_Projects_ProjectId",
                table: "ActivityLogs",
                column: "ProjectId",
                principalTable: "Projects",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_ActivityLogs_Users_UserId",
                table: "ActivityLogs",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Notifications_Projects_ProjectId",
                table: "Notifications",
                column: "ProjectId",
                principalTable: "Projects",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_TaskAssignments_Users_AssignedById",
                table: "TaskAssignments",
                column: "AssignedById",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_TaskAssignments_Users_UserId",
                table: "TaskAssignments",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_TaskComments_Users_UserId",
                table: "TaskComments",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Tasks_Projects_ProjectId",
                table: "Tasks",
                column: "ProjectId",
                principalTable: "Projects",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Tasks_Users_CreatedByUserId",
                table: "Tasks",
                column: "CreatedByUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_TaskStatusHistories_Users_ChangedByUserId",
                table: "TaskStatusHistories",
                column: "ChangedByUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ActivityLogs_Projects_ProjectId",
                table: "ActivityLogs");

            migrationBuilder.DropForeignKey(
                name: "FK_ActivityLogs_Users_UserId",
                table: "ActivityLogs");

            migrationBuilder.DropForeignKey(
                name: "FK_Notifications_Projects_ProjectId",
                table: "Notifications");

            migrationBuilder.DropForeignKey(
                name: "FK_TaskAssignments_Users_AssignedById",
                table: "TaskAssignments");

            migrationBuilder.DropForeignKey(
                name: "FK_TaskAssignments_Users_UserId",
                table: "TaskAssignments");

            migrationBuilder.DropForeignKey(
                name: "FK_TaskComments_Users_UserId",
                table: "TaskComments");

            migrationBuilder.DropForeignKey(
                name: "FK_Tasks_Projects_ProjectId",
                table: "Tasks");

            migrationBuilder.DropForeignKey(
                name: "FK_Tasks_Users_CreatedByUserId",
                table: "Tasks");

            migrationBuilder.DropForeignKey(
                name: "FK_TaskStatusHistories_Users_ChangedByUserId",
                table: "TaskStatusHistories");

            migrationBuilder.DropTable(
                name: "ProjectInvitations");

            migrationBuilder.DropTable(
                name: "ProjectMembers");

            migrationBuilder.DropTable(
                name: "Projects");

            migrationBuilder.DropIndex(
                name: "IX_Tasks_ProjectId",
                table: "Tasks");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Tasks_Status",
                table: "Tasks");

            migrationBuilder.DropIndex(
                name: "IX_TaskAssignments_Active_Task_User",
                table: "TaskAssignments");

            migrationBuilder.DropIndex(
                name: "IX_TaskAssignments_AssignedById",
                table: "TaskAssignments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TaskAssignments_Status",
                table: "TaskAssignments");

            migrationBuilder.DropIndex(
                name: "IX_Notifications_ProjectId",
                table: "Notifications");

            migrationBuilder.DropIndex(
                name: "IX_ActivityLogs_ProjectId",
                table: "ActivityLogs");

            migrationBuilder.DropColumn(
                name: "CompletedAt",
                table: "Tasks");

            migrationBuilder.DropColumn(
                name: "ProjectId",
                table: "Tasks");

            migrationBuilder.DropColumn(
                name: "AssignedById",
                table: "TaskAssignments");

            migrationBuilder.DropColumn(
                name: "EndedAt",
                table: "TaskAssignments");

            migrationBuilder.DropColumn(
                name: "Responsibility",
                table: "TaskAssignments");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "TaskAssignments");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "TaskAssignments");

            migrationBuilder.DropColumn(
                name: "ProjectId",
                table: "Notifications");

            migrationBuilder.DropColumn(
                name: "ProjectId",
                table: "ActivityLogs");

            migrationBuilder.AlterColumn<string>(
                name: "FullName",
                table: "Users",
                type: "text",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(200)",
                oldMaxLength: 200);

            migrationBuilder.AlterColumn<string>(
                name: "Email",
                table: "Users",
                type: "text",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(320)",
                oldMaxLength: 320);

            migrationBuilder.AlterColumn<string>(
                name: "OldStatus",
                table: "TaskStatusHistories",
                type: "text",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20);

            migrationBuilder.AlterColumn<string>(
                name: "NewStatus",
                table: "TaskStatusHistories",
                type: "text",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20);

            migrationBuilder.AlterColumn<string>(
                name: "Title",
                table: "Tasks",
                type: "text",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(300)",
                oldMaxLength: 300);

            migrationBuilder.AlterColumn<string>(
                name: "Status",
                table: "Tasks",
                type: "text",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20);

            migrationBuilder.AlterColumn<string>(
                name: "Description",
                table: "Tasks",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(4000)",
                oldMaxLength: 4000,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Content",
                table: "TaskComments",
                type: "text",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(4000)",
                oldMaxLength: 4000);

            migrationBuilder.AlterColumn<string>(
                name: "Title",
                table: "Notifications",
                type: "text",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(200)",
                oldMaxLength: 200);

            migrationBuilder.AlterColumn<string>(
                name: "Message",
                table: "Notifications",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(2000)",
                oldMaxLength: 2000,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Details",
                table: "ActivityLogs",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(2000)",
                oldMaxLength: 2000,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Action",
                table: "ActivityLogs",
                type: "text",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(100)",
                oldMaxLength: 100);

            migrationBuilder.CreateTable(
                name: "Roles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: true),
                    Name = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Roles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "UserRoles",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    RoleId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssignedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserRoles", x => new { x.UserId, x.RoleId });
                    table.ForeignKey(
                        name: "FK_UserRoles_Roles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "Roles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_UserRoles_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_UserRoles_RoleId",
                table: "UserRoles",
                column: "RoleId");

            migrationBuilder.AddForeignKey(
                name: "FK_ActivityLogs_Users_UserId",
                table: "ActivityLogs",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_TaskAssignments_Users_UserId",
                table: "TaskAssignments",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_TaskComments_Users_UserId",
                table: "TaskComments",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Tasks_Users_CreatedByUserId",
                table: "Tasks",
                column: "CreatedByUserId",
                principalTable: "Users",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_TaskStatusHistories_Users_ChangedByUserId",
                table: "TaskStatusHistories",
                column: "ChangedByUserId",
                principalTable: "Users",
                principalColumn: "Id");

            // Restore the legacy role assignments that were archived during
            // the upgrade. The archive table is intentionally retained.
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF to_regclass('public."LegacyUserRoleArchive"') IS NOT NULL THEN
                        INSERT INTO "Roles" ("Id", "Name", "Description", "CreatedAt")
                        SELECT DISTINCT ON ("RoleId")
                               "RoleId",
                               COALESCE("RoleName", 'Legacy role'),
                               "RoleDescription",
                               "ArchivedAt"
                        FROM "LegacyUserRoleArchive"
                        ORDER BY "RoleId", "ArchivedAt"
                        ON CONFLICT ("Id") DO NOTHING;

                        INSERT INTO "UserRoles" ("UserId", "RoleId", "AssignedAt")
                        SELECT DISTINCT ON ("UserId", "RoleId")
                               "UserId",
                               "RoleId",
                               "AssignedAt"
                        FROM "LegacyUserRoleArchive"
                        ORDER BY "UserId", "RoleId", "AssignedAt"
                        ON CONFLICT ("UserId", "RoleId") DO NOTHING;
                    END IF;
                END $$;
                """);

            // Map the new task statuses back to the legacy names as closely as
            // possible. New project-era statuses without a legacy equivalent
            // (InProgress, ForReview, Blocked, Cancelled) are left unchanged.
            migrationBuilder.Sql(
                """
                UPDATE "Tasks"
                SET "Status" = CASE "Status"
                    WHEN 'Pending' THEN 'Todo'
                    WHEN 'Completed' THEN 'Done'
                    ELSE "Status"
                END;

                UPDATE "TaskStatusHistories"
                SET "OldStatus" = CASE "OldStatus"
                        WHEN 'Pending' THEN 'Todo'
                        WHEN 'Completed' THEN 'Done'
                        ELSE "OldStatus"
                    END,
                    "NewStatus" = CASE "NewStatus"
                        WHEN 'Pending' THEN 'Todo'
                        WHEN 'Completed' THEN 'Done'
                        ELSE "NewStatus"
                    END;
                """);
        }
    }
}
