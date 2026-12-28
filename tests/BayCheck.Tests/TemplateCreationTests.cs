using BayCheck.Api.Controllers;
using BayCheck.Core;
using BayCheck.Core.Entities;
using BayCheck.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BayCheck.Tests;

public class TemplateCreationTests
{
    [Fact]
    public async Task DraftCanBeEditedButStaleOrPublishedVersionsCannot()
    {
        var context = new TestOrganizationContext();
        var options = new DbContextOptionsBuilder<BayCheckDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new BayCheckDbContext(options, context);
        var controller = new TemplatesController(db, context);
        var item = new TemplateItemRequest(1, "Original", null,
            InspectionItemResponseType.PassFail, Severity.High, true, false);
        var created = Assert.IsType<CreatedResult>(
            (await controller.Create(new CreateTemplateRequest("Checklist", null, [item]), CancellationToken.None)).Result);
        var template = Assert.IsType<TemplateResponse>(created.Value);
        var version = await db.TemplateVersions.SingleAsync();
        version.RowVersion = [1];
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var edited = await controller.UpdateDraft(template.Id, version.Id,
            new UpdateTemplateVersionRequest([item with { Question = "Corrected" },
                item with { DisplayOrder = 2, Question = "Added" }], Convert.ToBase64String([1]),
                "Corrected checklist", "Updated description"),
            CancellationToken.None);
        var response = Assert.IsType<TemplateVersionResponse>(Assert.IsType<OkObjectResult>(edited.Result).Value);
        Assert.Equal(["Corrected", "Added"], response.Items.Select(i => i.Question));
        Assert.Equal("Corrected checklist", (await db.Templates.SingleAsync()).Name);
        Assert.Equal(2, await db.AuditEvents.CountAsync());

        db.ChangeTracker.Clear();
        var stale = await controller.UpdateDraft(template.Id, version.Id,
            new UpdateTemplateVersionRequest([item], Convert.ToBase64String([2])),
            CancellationToken.None);
        Assert.IsType<ConflictObjectResult>(stale.Result);
        db.ChangeTracker.Clear();
        Assert.Equal(2, await db.AuditEvents.CountAsync());
        Assert.Equal(2, await db.TemplateItems.CountAsync());

        var reduced = await controller.UpdateDraft(template.Id, version.Id,
            new UpdateTemplateVersionRequest([item with { Question = "Corrected" }], Convert.ToBase64String([1])),
            CancellationToken.None);
        Assert.Single(Assert.IsType<TemplateVersionResponse>(Assert.IsType<OkObjectResult>(reduced.Result).Value).Items);
        Assert.Single(await db.TemplateItems.ToListAsync());

        var published = await controller.Publish(template.Id, version.Id,
            new PublishTemplateVersionRequest(Convert.ToBase64String([1])), CancellationToken.None);
        Assert.IsType<OkObjectResult>(published.Result);
        var rejected = await controller.UpdateDraft(template.Id, version.Id,
            new UpdateTemplateVersionRequest([item], Convert.ToBase64String([1])), CancellationToken.None);
        Assert.IsType<ConflictObjectResult>(rejected.Result);
    }

    [Fact]
    public async Task AdminCanCreateDraftAndPublishIt()
    {
        var context = new TestOrganizationContext();
        var options = new DbContextOptionsBuilder<BayCheckDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new BayCheckDbContext(options, context);
        var controller = new TemplatesController(db, context);
        var request = new CreateTemplateRequest(
            "Safety checklist",
            "Demo checklist",
            [new TemplateItemRequest(1, "Is the bay clear?", null,
                InspectionItemResponseType.PassFail, Severity.High, true, false)]);

        var result = await controller.Create(request, CancellationToken.None);

        var created = Assert.IsType<CreatedResult>(result.Result);
        var template = Assert.IsType<TemplateResponse>(created.Value);
        var draft = Assert.Single(template.Versions);
        Assert.Equal(TemplateVersionStatus.Draft, draft.Status);
        Assert.Single(draft.Items);

        var version = await db.TemplateVersions.SingleAsync();
        version.RowVersion = [1, 2, 3];
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var publishedResult = await controller.Publish(
            template.Id,
            draft.Id,
            new PublishTemplateVersionRequest(Convert.ToBase64String([1, 2, 3])),
            CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(publishedResult.Result);
        Assert.Equal(TemplateVersionStatus.Published, Assert.IsType<TemplateVersionResponse>(ok.Value).Status);
        Assert.Equal(2, await db.AuditEvents.CountAsync());
    }

    [Fact]
    public async Task AdminCannotCreateATemplateThatRequiresUnsupportedFileEvidence()
    {
        var context = new TestOrganizationContext();
        var options = new DbContextOptionsBuilder<BayCheckDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new BayCheckDbContext(options, context);
        var controller = new TemplatesController(db, context);
        var request = new CreateTemplateRequest(
            "Evidence checklist",
            null,
            [new TemplateItemRequest(1, "Is the bay clear?", null,
                InspectionItemResponseType.PassFail, Severity.High, true, true)]);

        var result = await controller.Create(request, CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result.Result);
        Assert.Empty(await db.Templates.ToListAsync());
    }

    [Fact]
    public async Task DraftFromAnotherOrganizationCannotBeEdited()
    {
        var owner = new TestOrganizationContext();
        var other = new TestOrganizationContext();
        var options = new DbContextOptionsBuilder<BayCheckDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var item = new TemplateItemRequest(1, "Question", null,
            InspectionItemResponseType.PassFail, Severity.Low, true, false);
        Guid templateId;
        Guid versionId;
        await using (var setup = new BayCheckDbContext(options, owner))
        {
            var result = await new TemplatesController(setup, owner).Create(
                new CreateTemplateRequest("Checklist", null, [item]), CancellationToken.None);
            var template = Assert.IsType<TemplateResponse>(Assert.IsType<CreatedResult>(result.Result).Value);
            templateId = template.Id;
            versionId = template.Versions[0].Id;
        }
        await using var db = new BayCheckDbContext(options, other);
        var rejected = await new TemplatesController(db, other).UpdateDraft(templateId, versionId,
            new UpdateTemplateVersionRequest([item], Convert.ToBase64String([1])), CancellationToken.None);
        Assert.IsType<NotFoundResult>(rejected.Result);
        Assert.Empty(await db.AuditEvents.ToListAsync());
    }

    private sealed class TestOrganizationContext : IOrganizationContext
    {
        public Guid OrganizationId { get; } = Guid.NewGuid();
        public string ActorUserId => "entra-admin";
        public string Email => "admin@example.com";
        public string DisplayName => "Admin";
        public IReadOnlyList<string> EntraRoles => ["BayCheck.Admin"];
    }
}
