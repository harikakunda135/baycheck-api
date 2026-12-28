using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BayCheck.Infrastructure.Migrations;

[DbContext(typeof(BayCheckDbContext))]
[Migration("20261228182600_SeedDemoStore")]
public sealed class SeedDemoStore : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            DECLARE @organizationId uniqueidentifier = '7ada774b-a422-4f34-b1f7-f9b5d8e749e9';
            DECLARE @actor nvarchar(200) = N'demo-seed-migration';
            DECLARE @now datetimeoffset = SYSDATETIMEOFFSET();
            DECLARE @storeId uniqueidentifier;

            IF NOT EXISTS (SELECT 1 FROM [Organizations] WHERE [Id] = @organizationId)
            BEGIN
                INSERT INTO [Organizations] ([Id], [Name], [CreatedAt])
                VALUES (@organizationId, N'BayCheck Demo', @now);

                INSERT INTO [AuditEvents] ([OrganizationId], [StoreId], [EntityType], [EntityId], [Action], [ActorUserId], [SummaryJson], [OccurredAt])
                VALUES (@organizationId, NULL, N'Organization', CONVERT(nvarchar(36), @organizationId), N'Created', @actor, N'{"source":"demo-seed"}', @now);
            END;

            SELECT @storeId = [Id]
            FROM [Stores]
            WHERE [OrganizationId] = @organizationId AND [Code] = N'STAR-ATV-SALES';

            IF @storeId IS NULL
            BEGIN
                SET @storeId = NEWID();
                INSERT INTO [Stores] ([Id], [OrganizationId], [Name], [Code], [IsActive], [CreatedAt])
                VALUES (@storeId, @organizationId, N'ATV SALES', N'STAR-ATV-SALES', 1, @now);

                INSERT INTO [AuditEvents] ([OrganizationId], [StoreId], [EntityType], [EntityId], [Action], [ActorUserId], [SummaryJson], [OccurredAt])
                VALUES (@organizationId, @storeId, N'Store', CONVERT(nvarchar(36), @storeId), N'Created', @actor, N'{"source":"demo-seed"}', @now);
            END
            ELSE IF NOT EXISTS (
                SELECT 1 FROM [Stores]
                WHERE [Id] = @storeId AND [OrganizationId] = @organizationId
                  AND [Name] = N'ATV SALES' AND [IsActive] = 1
            )
                THROW 51000, 'Existing demo store has an unexpected name or is inactive.', 1;

            DECLARE @seedUsers TABLE (
                [EntraObjectId] nvarchar(200) NOT NULL,
                [DisplayName] nvarchar(200) NOT NULL,
                [Email] nvarchar(320) NOT NULL,
                [Role] nvarchar(32) NOT NULL
            );
            INSERT INTO @seedUsers ([EntraObjectId], [DisplayName], [Email], [Role])
            VALUES
                (N'81db7f50-885d-4c0f-a914-f2e29eee20dc', N'BayCheck Admin', N'harikakunda135@gmail.com', N'Admin'),
                (N'51adae12-24f8-42b3-8c93-1a933f47e0d9', N'BayCheck Technician', N'harikakunda135reader@gmail.com', N'Technician');

            IF EXISTS (
                SELECT 1 FROM [Users] AS u
                INNER JOIN @seedUsers AS s ON s.[EntraObjectId] = u.[EntraObjectId]
                WHERE u.[OrganizationId] = @organizationId AND u.[IsActive] = 0
            )
                THROW 51001, 'An existing demo user is inactive; review the account before seeding.', 1;

            DECLARE @newUsers TABLE ([Id] uniqueidentifier NOT NULL);
            INSERT INTO [Users] ([Id], [OrganizationId], [EntraObjectId], [DisplayName], [Email], [IsActive], [CreatedAt])
            OUTPUT inserted.[Id] INTO @newUsers
            SELECT NEWID(), @organizationId, s.[EntraObjectId], s.[DisplayName], s.[Email], 1, @now
            FROM @seedUsers AS s
            WHERE NOT EXISTS (
                SELECT 1 FROM [Users] AS u
                WHERE u.[OrganizationId] = @organizationId AND u.[EntraObjectId] = s.[EntraObjectId]
            );

            INSERT INTO [AuditEvents] ([OrganizationId], [StoreId], [EntityType], [EntityId], [Action], [ActorUserId], [SummaryJson], [OccurredAt])
            SELECT @organizationId, NULL, N'BayCheckUser', CONVERT(nvarchar(36), [Id]), N'Created', @actor, N'{"source":"demo-seed"}', @now
            FROM @newUsers;

            IF EXISTS (
                SELECT 1 FROM [StoreMemberships] AS m
                INNER JOIN [Users] AS u ON u.[Id] = m.[UserId] AND u.[OrganizationId] = @organizationId
                INNER JOIN @seedUsers AS s ON s.[EntraObjectId] = u.[EntraObjectId]
                WHERE m.[OrganizationId] = @organizationId AND m.[StoreId] = @storeId
                  AND (m.[IsActive] = 0 OR m.[Role] <> s.[Role])
            )
                THROW 51002, 'An existing demo membership is inactive or has a different role.', 1;

            DECLARE @newMemberships TABLE ([Id] uniqueidentifier NOT NULL);
            INSERT INTO [StoreMemberships] ([Id], [OrganizationId], [UserId], [StoreId], [Role], [IsActive], [CreatedAt])
            OUTPUT inserted.[Id] INTO @newMemberships
            SELECT NEWID(), @organizationId, u.[Id], @storeId, s.[Role], 1, @now
            FROM @seedUsers AS s
            INNER JOIN [Users] AS u ON u.[OrganizationId] = @organizationId AND u.[EntraObjectId] = s.[EntraObjectId]
            WHERE NOT EXISTS (
                SELECT 1 FROM [StoreMemberships] AS m
                WHERE m.[OrganizationId] = @organizationId AND m.[StoreId] = @storeId AND m.[UserId] = u.[Id]
            );

            INSERT INTO [AuditEvents] ([OrganizationId], [StoreId], [EntityType], [EntityId], [Action], [ActorUserId], [SummaryJson], [OccurredAt])
            SELECT @organizationId, @storeId, N'StoreMembership', CONVERT(nvarchar(36), [Id]), N'Created', @actor, N'{"source":"demo-seed"}', @now
            FROM @newMemberships;

            DECLARE @technicianId uniqueidentifier = (
                SELECT [Id] FROM [Users]
                WHERE [OrganizationId] = @organizationId AND [EntraObjectId] = N'51adae12-24f8-42b3-8c93-1a933f47e0d9'
            );
            DECLARE @adminId uniqueidentifier = (
                SELECT [Id] FROM [Users]
                WHERE [OrganizationId] = @organizationId AND [EntraObjectId] = N'81db7f50-885d-4c0f-a914-f2e29eee20dc'
            );
            DECLARE @demoTemplates TABLE (
                [Id] uniqueidentifier NOT NULL,
                [VersionId] uniqueidentifier NOT NULL,
                [Name] nvarchar(200) NOT NULL,
                [Description] nvarchar(1000) NOT NULL
            );
            INSERT INTO @demoTemplates ([Id], [VersionId], [Name], [Description])
            VALUES
                ('9fcce101-bec1-4ad0-9e90-000000000001', '9fcce102-bec1-4ad0-9e90-000000000001',
                 N'DEMO - Service Bay Safety', N'Fictional demo checklist for a service bay.'),
                ('9fcce101-bec1-4ad0-9e90-000000000002', '9fcce102-bec1-4ad0-9e90-000000000002',
                 N'DEMO - ATV Equipment Readiness', N'Fictional demo checklist for ATV service equipment.');

            IF EXISTS (
                SELECT 1 FROM [Templates] AS t
                INNER JOIN @demoTemplates AS d
                    ON t.[Id] = d.[Id] OR (t.[OrganizationId] = @organizationId AND t.[Name] = d.[Name])
            ) OR EXISTS (
                SELECT 1 FROM [TemplateVersions] AS v INNER JOIN @demoTemplates AS d ON v.[Id] = d.[VersionId]
            )
                THROW 51003, 'A demo template already exists or its seed ID is in use; review before seeding.', 1;

            INSERT INTO [Templates] ([Id], [OrganizationId], [Name], [Description], [IsActive], [CreatedAt])
            SELECT [Id], @organizationId, [Name], [Description], 1, DATEADD(day, -30, @now)
            FROM @demoTemplates;
            INSERT INTO [TemplateVersions] ([Id], [OrganizationId], [TemplateId], [Version], [Status], [PublishedAt], [PublishedByUserId])
            SELECT [VersionId], @organizationId, [Id], 1, N'Published', DATEADD(day, -29, @now), @actor
            FROM @demoTemplates;

            INSERT INTO [AuditEvents] ([OrganizationId], [StoreId], [EntityType], [EntityId], [Action], [ActorUserId], [SummaryJson], [OccurredAt])
            SELECT @organizationId, NULL, N'InspectionTemplate', CONVERT(nvarchar(36), [Id]), N'Seeded', @actor, N'{"source":"fictional-demo"}', @now
            FROM @demoTemplates
            UNION ALL
            SELECT @organizationId, NULL, N'TemplateVersion', CONVERT(nvarchar(36), [VersionId]), N'Seeded', @actor, N'{"source":"fictional-demo"}', @now
            FROM @demoTemplates;

            DECLARE @demoItems TABLE (
                [Id] uniqueidentifier NOT NULL,
                [VersionId] uniqueidentifier NOT NULL,
                [DisplayOrder] int NOT NULL,
                [Question] nvarchar(500) NOT NULL,
                [Severity] nvarchar(32) NOT NULL
            );
            INSERT INTO @demoItems ([Id], [VersionId], [DisplayOrder], [Question], [Severity])
            VALUES
                (NEWID(), '9fcce102-bec1-4ad0-9e90-000000000001', 1, N'DEMO: Are walkways clear of trip hazards?', N'High'),
                (NEWID(), '9fcce102-bec1-4ad0-9e90-000000000001', 2, N'DEMO: Are tools stored safely?', N'Medium'),
                (NEWID(), '9fcce102-bec1-4ad0-9e90-000000000001', 3, N'DEMO: Is the work area clean?', N'Low'),
                (NEWID(), '9fcce102-bec1-4ad0-9e90-000000000002', 1, N'DEMO: Is lifting equipment ready for use?', N'High'),
                (NEWID(), '9fcce102-bec1-4ad0-9e90-000000000002', 2, N'DEMO: Is protective equipment available?', N'Medium'),
                (NEWID(), '9fcce102-bec1-4ad0-9e90-000000000002', 3, N'DEMO: Are inspection records available?', N'Low');

            INSERT INTO [TemplateItems] ([Id], [OrganizationId], [TemplateVersionId], [DisplayOrder], [Question], [Instructions], [ResponseType], [DefaultSeverity], [RequiresFailureNote], [RequiresFailureEvidence])
            SELECT [Id], @organizationId, [VersionId], [DisplayOrder], [Question], N'Fictional demo item.', N'PassFail', [Severity], 1, 0
            FROM @demoItems;
            INSERT INTO [AuditEvents] ([OrganizationId], [StoreId], [EntityType], [EntityId], [Action], [ActorUserId], [SummaryJson], [OccurredAt])
            SELECT @organizationId, NULL, N'TemplateItem', CONVERT(nvarchar(36), [Id]), N'Seeded', @actor, N'{"source":"fictional-demo"}', @now
            FROM @demoItems;

            DECLARE @demoInspections TABLE (
                [Id] uniqueidentifier NOT NULL,
                [VersionId] uniqueidentifier NOT NULL,
                [Number] int NOT NULL,
                [StartedAt] datetimeoffset NOT NULL
            );
            INSERT INTO @demoInspections ([Id], [VersionId], [Number], [StartedAt])
            VALUES
                (NEWID(), '9fcce102-bec1-4ad0-9e90-000000000001', 1, DATEADD(day, -10, @now)),
                (NEWID(), '9fcce102-bec1-4ad0-9e90-000000000002', 2, DATEADD(day, -8, @now)),
                (NEWID(), '9fcce102-bec1-4ad0-9e90-000000000001', 3, DATEADD(day, -6, @now)),
                (NEWID(), '9fcce102-bec1-4ad0-9e90-000000000002', 4, DATEADD(day, -4, @now)),
                (NEWID(), '9fcce102-bec1-4ad0-9e90-000000000001', 5, DATEADD(day, -2, @now)),
                (NEWID(), '9fcce102-bec1-4ad0-9e90-000000000002', 6, DATEADD(day, -1, @now));

            INSERT INTO [Inspections] ([Id], [OrganizationId], [StoreId], [TemplateVersionId], [CreatedByUserId], [Status], [StartedAt], [SubmittedAt], [IdempotencyKey])
            SELECT [Id], @organizationId, @storeId, [VersionId], @technicianId,
                   CASE WHEN [Number] = 6 THEN N'Draft' ELSE N'Submitted' END,
                   [StartedAt], CASE WHEN [Number] = 6 THEN NULL ELSE DATEADD(hour, 2, [StartedAt]) END, NULL
            FROM @demoInspections;
            INSERT INTO [AuditEvents] ([OrganizationId], [StoreId], [EntityType], [EntityId], [Action], [ActorUserId], [SummaryJson], [OccurredAt])
            SELECT @organizationId, @storeId, N'Inspection', CONVERT(nvarchar(36), [Id]), N'Seeded', @actor, N'{"source":"fictional-demo"}', @now
            FROM @demoInspections;

            DECLARE @demoAnswers TABLE (
                [Id] uniqueidentifier NOT NULL,
                [InspectionId] uniqueidentifier NOT NULL,
                [ItemId] uniqueidentifier NOT NULL,
                [Question] nvarchar(500) NOT NULL,
                [Severity] nvarchar(32) NOT NULL,
                [DisplayOrder] int NOT NULL,
                [Passed] bit NULL,
                [Note] nvarchar(4000) NULL
            );
            INSERT INTO @demoAnswers ([Id], [InspectionId], [ItemId], [Question], [Severity], [DisplayOrder], [Passed], [Note])
            SELECT NEWID(), i.[Id], item.[Id], item.[Question], item.[Severity], item.[DisplayOrder],
                   CASE WHEN i.[Number] = 6 AND item.[DisplayOrder] > 1 THEN NULL
                        WHEN i.[Number] <= 4 AND item.[DisplayOrder] = 1 THEN 0 ELSE 1 END,
                   CASE WHEN i.[Number] <= 4 AND item.[DisplayOrder] = 1 THEN N'DEMO ONLY: fictional issue requiring follow-up.' ELSE NULL END
            FROM @demoInspections AS i
            INNER JOIN @demoItems AS item ON item.[VersionId] = i.[VersionId];

            INSERT INTO [InspectionAnswers] ([Id], [OrganizationId], [InspectionId], [TemplateItemId], [QuestionSnapshot], [SeveritySnapshot], [DisplayOrderSnapshot], [Passed], [NotApplicable], [Note])
            SELECT [Id], @organizationId, [InspectionId], [ItemId], [Question], [Severity], [DisplayOrder], [Passed], 0, [Note]
            FROM @demoAnswers;
            INSERT INTO [AuditEvents] ([OrganizationId], [StoreId], [EntityType], [EntityId], [Action], [ActorUserId], [SummaryJson], [OccurredAt])
            SELECT @organizationId, @storeId, N'InspectionAnswer', CONVERT(nvarchar(36), [Id]), N'Seeded', @actor, N'{"source":"fictional-demo"}', @now
            FROM @demoAnswers;

            DECLARE @demoActions TABLE (
                [Id] uniqueidentifier NOT NULL,
                [AnswerId] uniqueidentifier NOT NULL,
                [Number] int NOT NULL,
                [CreatedAt] datetimeoffset NOT NULL
            );
            INSERT INTO @demoActions ([Id], [AnswerId], [Number], [CreatedAt])
            SELECT NEWID(), a.[Id], i.[Number], DATEADD(hour, 2, i.[StartedAt])
            FROM @demoAnswers AS a
            INNER JOIN @demoInspections AS i ON i.[Id] = a.[InspectionId]
            WHERE a.[Passed] = 0;

            INSERT INTO [CorrectiveActions] ([Id], [OrganizationId], [StoreId], [InspectionAnswerId], [AssignedToUserId], [FixedByUserId], [VerifiedByUserId], [Severity], [DueDate], [Status], [FixNotes], [RejectionReason], [CreatedAt], [UpdatedAt], [FixedAt], [VerifiedAt])
            SELECT a.[Id], @organizationId, @storeId, a.[AnswerId],
                   CASE WHEN a.[Number] = 4 THEN NULL ELSE @technicianId END,
                   CASE WHEN a.[Number] IN (2, 3) THEN @technicianId ELSE NULL END,
                   CASE WHEN a.[Number] = 3 THEN @adminId ELSE NULL END,
                   answer.[Severity],
                   DATEADD(day, CASE a.[Number] WHEN 1 THEN -2 WHEN 2 THEN -1 WHEN 3 THEN -2 ELSE 2 END, CONVERT(date, @now)),
                   CASE a.[Number] WHEN 2 THEN N'Fixed' WHEN 3 THEN N'Verified' ELSE N'Open' END,
                   CASE WHEN a.[Number] IN (2, 3) THEN N'DEMO ONLY: fictional corrective work completed.' ELSE NULL END,
                   NULL, a.[CreatedAt],
                   CASE WHEN a.[Number] = 3 THEN DATEADD(hour, 4, a.[CreatedAt])
                        WHEN a.[Number] = 2 THEN DATEADD(hour, 2, a.[CreatedAt]) ELSE a.[CreatedAt] END,
                   CASE WHEN a.[Number] IN (2, 3) THEN DATEADD(hour, 2, a.[CreatedAt]) ELSE NULL END,
                   CASE WHEN a.[Number] = 3 THEN DATEADD(hour, 4, a.[CreatedAt]) ELSE NULL END
            FROM @demoActions AS a
            INNER JOIN @demoAnswers AS answer ON answer.[Id] = a.[AnswerId];
            INSERT INTO [AuditEvents] ([OrganizationId], [StoreId], [EntityType], [EntityId], [Action], [ActorUserId], [SummaryJson], [OccurredAt])
            SELECT @organizationId, @storeId, N'CorrectiveAction', CONVERT(nvarchar(36), [Id]), N'Seeded', @actor, N'{"source":"fictional-demo"}', @now
            FROM @demoActions;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("The demo seed migration cannot be rolled back because audit events are append-only.");
}
