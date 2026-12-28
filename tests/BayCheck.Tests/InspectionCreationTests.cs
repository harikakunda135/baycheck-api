using BayCheck.Api.Authentication;
using BayCheck.Api.Controllers;
using BayCheck.Core;
using BayCheck.Core.Entities;
using BayCheck.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BayCheck.Tests;

public class InspectionCreationTests
{
    [Fact]
    public async Task ResponseTypesAreEnforcedOnSaveAndLegacyDraftSubmission()
    {
        var context = new TestOrganizationContext();
        var options = new DbContextOptionsBuilder<BayCheckDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new BayCheckDbContext(options, context);
        var user = new BayCheckUser
        {
            OrganizationId = context.OrganizationId,
            EntraObjectId = context.ActorUserId,
            DisplayName = "Admin",
            Email = "admin@example.com"
        };
        var store = new Store
        {
            OrganizationId = context.OrganizationId,
            Name = "Store",
            Code = "STORE"
        };
        var version = new TemplateVersion
        {
            OrganizationId = context.OrganizationId,
            Version = 1,
            Status = TemplateVersionStatus.Published,
            Template = new InspectionTemplate
            {
                OrganizationId = context.OrganizationId,
                Name = "Checklist"
            },
            Items =
            [
                new TemplateItem
                {
                    OrganizationId = context.OrganizationId,
                    DisplayOrder = 1,
                    Question = "Required",
                    ResponseType = InspectionItemResponseType.PassFail
                },
                new TemplateItem
                {
                    OrganizationId = context.OrganizationId,
                    DisplayOrder = 2,
                    Question = "Optional",
                    ResponseType = InspectionItemResponseType.PassFailNotApplicable,
                    RequiresFailureNote = false
                }
            ]
        };
        db.Users.Add(user);
        db.Stores.Add(store);
        db.StoreMemberships.Add(new StoreMembership
        {
            OrganizationId = context.OrganizationId,
            StoreId = store.Id,
            UserId = user.Id,
            Role = BayCheckRole.Admin
        });
        db.TemplateVersions.Add(version);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var controller = new InspectionsController(db, context, new StoreAccessService(db, context))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        var created = await controller.Create(new CreateInspectionRequest(store.Id, version.Id), CancellationToken.None);
        var response = Assert.IsType<InspectionResponse>(Assert.IsType<CreatedAtActionResult>(created.Result).Value);
        Assert.Equal(InspectionItemResponseType.PassFail, response.Answers[0].ResponseType);
        Assert.Equal(InspectionItemResponseType.PassFailNotApplicable, response.Answers[1].ResponseType);
        Assert.False(response.Answers[1].RequiresFailureNote);

        var bad = await controller.SaveAnswers(response.Id,
            new SaveInspectionAnswersRequest([new(response.Answers[0].TemplateItemId, null, true, null)]),
            CancellationToken.None);
        Assert.Equal(400, Assert.IsType<BadRequestObjectResult>(bad.Result).StatusCode);
        var good = await controller.SaveAnswers(response.Id,
            new SaveInspectionAnswersRequest([new(response.Answers[1].TemplateItemId, null, true, null)]),
            CancellationToken.None);
        Assert.IsType<OkObjectResult>(good.Result);

        var inspection = await db.Inspections.Include(i => i.Answers).SingleAsync();
        inspection.RowVersion = [1];
        inspection.Answers.Single(i => i.TemplateItemId == response.Answers[0].TemplateItemId).NotApplicable = true;
        var optionalFailure = inspection.Answers.Single(i =>
            i.TemplateItemId == response.Answers[1].TemplateItemId);
        optionalFailure.Passed = false;
        optionalFailure.NotApplicable = false;
        await db.SaveChangesAsync();
        var rejected = await controller.Submit(response.Id,
            new SubmitInspectionRequest(Convert.ToBase64String([1])), CancellationToken.None);
        Assert.Equal(400, Assert.IsType<BadRequestObjectResult>(rejected.Result).StatusCode);
        Assert.Equal(InspectionStatus.Draft, inspection.Status);
        var repaired = await controller.SaveAnswers(response.Id,
            new SaveInspectionAnswersRequest([new(response.Answers[0].TemplateItemId, false, false, null)]),
            CancellationToken.None);
        Assert.IsType<OkObjectResult>(repaired.Result);
        var requiredNote = await controller.Submit(response.Id,
            new SubmitInspectionRequest(Convert.ToBase64String([1])), CancellationToken.None);
        Assert.Equal(400, Assert.IsType<BadRequestObjectResult>(requiredNote.Result).StatusCode);
        await controller.SaveAnswers(response.Id,
            new SaveInspectionAnswersRequest([new(response.Answers[0].TemplateItemId, true, false, null)]),
            CancellationToken.None);
        var submitted = await controller.Submit(response.Id,
            new SubmitInspectionRequest(Convert.ToBase64String([1])), CancellationToken.None);
        Assert.Equal(InspectionStatus.Submitted,
            Assert.IsType<InspectionResponse>(Assert.IsType<OkObjectResult>(submitted.Result).Value).Status);
        Assert.Single(await db.CorrectiveActions.ToListAsync());
    }

    [Fact]
    public async Task CreateUsesExistingUserWithoutInsertingAnotherUser()
    {
        var context = new TestOrganizationContext();
        var options = new DbContextOptionsBuilder<BayCheckDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var user = new BayCheckUser
        {
            OrganizationId = context.OrganizationId,
            EntraObjectId = context.ActorUserId,
            DisplayName = "Demo Admin",
            Email = "admin@example.com"
        };
        var store = new Store
        {
            OrganizationId = context.OrganizationId,
            Name = "Demo Store",
            Code = "DEMO"
        };
        var otherStore = new Store
        {
            OrganizationId = context.OrganizationId,
            Name = "Second Store",
            Code = "SECOND"
        };
        var template = new InspectionTemplate
        {
            OrganizationId = context.OrganizationId,
            Name = "Demo Checklist"
        };
        var version = new TemplateVersion
        {
            OrganizationId = context.OrganizationId,
            TemplateId = template.Id,
            Template = template,
            Version = 1,
            Status = TemplateVersionStatus.Published,
            Items =
            [
                new TemplateItem
                {
                    OrganizationId = context.OrganizationId,
                    DisplayOrder = 1,
                    Question = "Is the bay clear?"
                }
            ]
        };
        await using (var setup = new BayCheckDbContext(options, context))
        {
            setup.Users.Add(user);
            setup.Stores.AddRange(store, otherStore);
            setup.StoreMemberships.Add(new StoreMembership
            {
                OrganizationId = context.OrganizationId,
                StoreId = store.Id,
                UserId = user.Id,
                Role = BayCheckRole.Admin
            });
            setup.StoreMemberships.Add(new StoreMembership
            {
                OrganizationId = context.OrganizationId,
                StoreId = otherStore.Id,
                UserId = user.Id,
                Role = BayCheckRole.Admin
            });
            setup.TemplateVersions.Add(version);
            await setup.SaveChangesAsync();
        }

        await using var db = new BayCheckDbContext(options, context);
        var controller = new InspectionsController(db, context, new StoreAccessService(db, context))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        controller.Request.Headers["Idempotency-Key"] = "demo-inspection";

        var result = await controller.Create(
            new CreateInspectionRequest(store.Id, version.Id),
            CancellationToken.None);

        var created = Assert.IsType<CreatedAtActionResult>(result.Result);
        var response = Assert.IsType<InspectionResponse>(created.Value);
        Assert.Equal(user.DisplayName, response.CreatedByDisplayName);
        Assert.Single(response.Answers);

        var retry = await controller.Create(
            new CreateInspectionRequest(store.Id, version.Id),
            CancellationToken.None);
        var existing = Assert.IsType<OkObjectResult>(retry.Result);
        Assert.Equal(response.Id, Assert.IsType<InspectionResponse>(existing.Value).Id);

        var reusedForDifferentStore = await controller.Create(
            new CreateInspectionRequest(otherStore.Id, version.Id),
            CancellationToken.None);
        Assert.IsType<ConflictObjectResult>(reusedForDifferentStore.Result);
        Assert.Equal(1, await db.Users.CountAsync());
        Assert.Equal(1, await db.Inspections.CountAsync());
        Assert.Single(await db.AuditEvents.ToListAsync());
    }

    private sealed class TestOrganizationContext : IOrganizationContext
    {
        public Guid OrganizationId { get; } = Guid.NewGuid();
        public string ActorUserId => "entra-admin";
        public string Email => "admin@example.com";
        public string DisplayName => "Demo Admin";
        public IReadOnlyList<string> EntraRoles => [BayCheckRoles.Admin];
    }
}
