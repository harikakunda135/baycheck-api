using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WorkLedger.Infrastructure.Migrations;

[DbContext(typeof(WorkflowDbContext))]
[Migration("20261227193000_AddTimesheetWorkflow")]
public partial class AddTimesheetWorkflow : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF NOT EXISTS (
                SELECT 1
                FROM [Templates]
                WHERE [TenantId] = '7ada774b-a422-4f34-b1f7-f9b5d8e749e9'
                  AND [Code] = 'WEEKLY_TIMESHEET'
            )
            BEGIN
                INSERT INTO [Templates] ([Id], [TenantId], [Code], [Name], [SchemaJson], [IsActive])
                VALUES (
                    'a87f8b7b-c4d6-4bbf-9ce5-c1436b2f18a1',
                    '7ada774b-a422-4f34-b1f7-f9b5d8e749e9',
                    'WEEKLY_TIMESHEET',
                    'Weekly Timesheet',
                    '{"type":"object","properties":{"employeeName":{"type":"string","minLength":1},"weekEnding":{"type":"string","format":"date"},"project":{"type":"string","enum":["Northwind modernization","Atlas platform","Internal operations"]},"totalHours":{"type":"number","minimum":1,"maximum":80},"notes":{"type":"string"}},"required":["employeeName","weekEnding","project","totalHours"]}',
                    1
                );
            END;

            INSERT INTO [Submissions] (
                [Id], [TenantId], [TemplateId], [CreatedByUserId], [CreatedByEmail], [Status],
                [PayloadJson], [IdempotencyKey], [CreatedAt], [UpdatedAt]
            )
            SELECT
                source.[Id],
                '7ada774b-a422-4f34-b1f7-f9b5d8e749e9',
                (SELECT [Id] FROM [Templates] WHERE [TenantId] = '7ada774b-a422-4f34-b1f7-f9b5d8e749e9' AND [Code] = 'WEEKLY_TIMESHEET'),
                source.[CreatedByUserId],
                source.[CreatedByEmail],
                source.[Status],
                source.[PayloadJson],
                source.[IdempotencyKey],
                source.[CreatedAt],
                source.[UpdatedAt]
            FROM (
                SELECT
                    'd2b4c37d-17ad-414b-a4b1-a7e2ea6e7201' AS [Id],
                    'maya.thompson' AS [CreatedByUserId],
                    'maya@northwind.dev' AS [CreatedByEmail],
                    'InReview' AS [Status],
                    '{"employeeName":"Maya Thompson","weekEnding":"2026-12-25","project":"Northwind modernization","totalHours":40,"notes":"Completed client portal migration and release support."}' AS [PayloadJson],
                    'seed-timesheet-2026-1225-maya' AS [IdempotencyKey],
                    CAST('2026-12-26T09:15:00.0000000-06:00' AS datetimeoffset) AS [CreatedAt],
                    CAST('2026-12-27T08:40:00.0000000-06:00' AS datetimeoffset) AS [UpdatedAt]
                UNION ALL
                SELECT
                    'd2b4c37d-17ad-414b-a4b1-a7e2ea6e7202',
                    'liam.chen',
                    'liam@northwind.dev',
                    'Submitted',
                    '{"employeeName":"Liam Chen","weekEnding":"2026-12-25","project":"Atlas platform","totalHours":37.5,"notes":"Sprint development and accessibility fixes."}',
                    'seed-timesheet-2026-1225-liam',
                    CAST('2026-12-26T14:20:00.0000000-06:00' AS datetimeoffset),
                    CAST('2026-12-26T14:20:00.0000000-06:00' AS datetimeoffset)
                UNION ALL
                SELECT
                    'd2b4c37d-17ad-414b-a4b1-a7e2ea6e7203',
                    'noah.williams',
                    'noah@northwind.dev',
                    'Approved',
                    '{"employeeName":"Noah Williams","weekEnding":"2026-12-18","project":"Northwind modernization","totalHours":40,"notes":"API integration and production readiness."}',
                    'seed-timesheet-2026-1218-noah',
                    CAST('2026-12-19T10:05:00.0000000-06:00' AS datetimeoffset),
                    CAST('2026-12-22T15:30:00.0000000-06:00' AS datetimeoffset)
            ) AS source
            WHERE NOT EXISTS (
                SELECT 1
                FROM [Submissions] existing
                WHERE existing.[Id] = source.[Id]
                   OR existing.[IdempotencyKey] = source.[IdempotencyKey]
            );

            INSERT INTO [AuditEvents] (
                [TenantId], [EntityType], [EntityId], [Action],
                [ActorUserId], [SummaryJson], [OccurredAt]
            )
            SELECT
                submissions.[TenantId],
                'Submission',
                CONVERT(nvarchar(200), submissions.[Id]),
                'Created',
                submissions.[CreatedByUserId],
                CONCAT('{"templateId":"', CONVERT(nvarchar(36), submissions.[TemplateId]), '","status":"Draft"}'),
                submissions.[CreatedAt]
            FROM [Submissions] submissions
            WHERE submissions.[Id] IN (
                    'd2b4c37d-17ad-414b-a4b1-a7e2ea6e7201',
                    'd2b4c37d-17ad-414b-a4b1-a7e2ea6e7202',
                    'd2b4c37d-17ad-414b-a4b1-a7e2ea6e7203'
                )
              AND NOT EXISTS (
                  SELECT 1
                  FROM [AuditEvents] audit
                  WHERE audit.[EntityId] = CONVERT(nvarchar(200), submissions.[Id])
                    AND audit.[Action] = 'Created'
              );

            IF NOT EXISTS (
                SELECT 1 FROM [AuditEvents]
                WHERE [EntityId] = 'd2b4c37d-17ad-414b-a4b1-a7e2ea6e7201'
                  AND [Action] = 'Transitioned'
            )
            INSERT INTO [AuditEvents] ([TenantId], [EntityType], [EntityId], [Action], [ActorUserId], [SummaryJson], [OccurredAt])
            VALUES (
                '7ada774b-a422-4f34-b1f7-f9b5d8e749e9',
                'Submission',
                'd2b4c37d-17ad-414b-a4b1-a7e2ea6e7201',
                'Transitioned',
                'alex.morgan',
                '{"from":"Submitted","to":"InReview","reason":"Review started"}',
                '2026-12-27T08:40:00.0000000-06:00'
            );

            IF NOT EXISTS (
                SELECT 1 FROM [AuditEvents]
                WHERE [EntityId] = 'd2b4c37d-17ad-414b-a4b1-a7e2ea6e7202'
                  AND [Action] = 'Transitioned'
            )
            INSERT INTO [AuditEvents] ([TenantId], [EntityType], [EntityId], [Action], [ActorUserId], [SummaryJson], [OccurredAt])
            VALUES (
                '7ada774b-a422-4f34-b1f7-f9b5d8e749e9',
                'Submission',
                'd2b4c37d-17ad-414b-a4b1-a7e2ea6e7202',
                'Transitioned',
                'liam.chen',
                '{"from":"Draft","to":"Submitted","reason":"Ready for manager review"}',
                '2026-12-26T14:20:00.0000000-06:00'
            );

            IF NOT EXISTS (
                SELECT 1 FROM [AuditEvents]
                WHERE [EntityId] = 'd2b4c37d-17ad-414b-a4b1-a7e2ea6e7203'
                  AND [Action] = 'Transitioned'
                  AND [SummaryJson] LIKE '%"to":"Approved"%'
            )
            INSERT INTO [AuditEvents] ([TenantId], [EntityType], [EntityId], [Action], [ActorUserId], [SummaryJson], [OccurredAt])
            VALUES (
                '7ada774b-a422-4f34-b1f7-f9b5d8e749e9',
                'Submission',
                'd2b4c37d-17ad-414b-a4b1-a7e2ea6e7203',
                'Transitioned',
                'alex.morgan',
                '{"from":"InReview","to":"Approved","reason":"Hours and project allocation verified"}',
                '2026-12-22T15:30:00.0000000-06:00'
            );
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            DELETE FROM [AuditEvents]
            WHERE [EntityId] IN (
                'd2b4c37d-17ad-414b-a4b1-a7e2ea6e7201',
                'd2b4c37d-17ad-414b-a4b1-a7e2ea6e7202',
                'd2b4c37d-17ad-414b-a4b1-a7e2ea6e7203'
            );

            DELETE FROM [Submissions]
            WHERE [Id] IN (
                'd2b4c37d-17ad-414b-a4b1-a7e2ea6e7201',
                'd2b4c37d-17ad-414b-a4b1-a7e2ea6e7202',
                'd2b4c37d-17ad-414b-a4b1-a7e2ea6e7203'
            );

            DELETE FROM [Templates]
            WHERE [Id] = 'a87f8b7b-c4d6-4bbf-9ce5-c1436b2f18a1'
              AND NOT EXISTS (
                  SELECT 1 FROM [Submissions]
                  WHERE [TemplateId] = 'a87f8b7b-c4d6-4bbf-9ce5-c1436b2f18a1'
              );
            """);
    }
}
