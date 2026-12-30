using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Api.Controllers.CMS;
using ATOGRegistration.Application.Helpers;
using ATOGRegistration.CMS.Interfaces;
using ATOGRegistration.CMS.Models;

namespace ATOGRegistration.Infrastructure.Tests
{
    public class LandingSectionsApiTests
    {
        [Fact]
        public void Only_published_read_is_anonymous_and_every_admin_action_requires_super_admin()
        {
            var actions = typeof(LandingSectionsController).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly);
            var published = Assert.Single(actions, method => method.Name == nameof(LandingSectionsController.Published));
            Assert.NotNull(published.GetCustomAttribute<AllowAnonymousAttribute>());
            var anonymousActions = actions.Where(method => method.GetCustomAttribute<AllowAnonymousAttribute>() != null).ToArray();
            Assert.Equal(2, anonymousActions.Length);
            var adminActions = actions.Where(method => method.GetCustomAttribute<AllowAnonymousAttribute>() == null).ToArray();
            Assert.Equal(7, adminActions.Length);
            foreach (var action in adminActions)
            {
                Assert.Equal(AppRoles.SuperAdmin, action.GetCustomAttribute<AuthorizeAttribute>()?.Roles);
            }
            foreach (var name in new[] { nameof(LandingSectionsController.List), nameof(LandingSectionsController.Draft) })
                Assert.True(actions.Single(action => action.Name == name).GetCustomAttribute<ResponseCacheAttribute>()?.NoStore);
        }

        [Fact]
        public async Task Published_read_does_not_invoke_administrative_listing()
        {
            var service = new FakeService();
            var response = await new LandingSectionsController(service).Published(default);
            Assert.IsType<OkObjectResult>(response);
            Assert.Equal(1, service.PublishedCalls);
        }

        [Fact]
        public async Task Save_translates_conflict_and_missing_section()
        {
            var service = new FakeService { SaveFailure = new DbUpdateConcurrencyException() };
            var controller = new LandingSectionsController(service)
            {
                ControllerContext = new ControllerContext { HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext() }
            };
            Assert.IsType<ConflictObjectResult>(await controller.Save("key", new SaveLandingSectionRequest(), default));
            service.SaveFailure = new KeyNotFoundException("Section not found.");
            Assert.IsType<NotFoundObjectResult>(await controller.Save("key", new SaveLandingSectionRequest(), default));
        }

        [Fact]
        public async Task Draft_returns_not_found_or_bad_request_as_appropriate()
        {
            var service = new FakeService();
            var controller = new LandingSectionsController(service);
            Assert.IsType<NotFoundObjectResult>(await controller.Draft("missing", default));
            service.DraftFailure = new ArgumentException("Invalid key.");
            Assert.IsType<BadRequestObjectResult>(await controller.Draft("invalid", default));
        }

        private sealed class FakeService : ILandingSectionService
        {
            public int PublishedCalls { get; private set; }
            public Exception? SaveFailure { get; set; }
            public Exception? DraftFailure { get; set; }
            public Task<IReadOnlyList<PublishedLandingSectionDto>> GetPublishedAsync(CancellationToken cancellationToken)
            {
                PublishedCalls++;
                return Task.FromResult<IReadOnlyList<PublishedLandingSectionDto>>(Array.Empty<PublishedLandingSectionDto>());
            }
            public Task<LandingSectionDto?> GetDraftAsync(string key, CancellationToken cancellationToken)
            {
                if (DraftFailure != null) throw DraftFailure;
                return Task.FromResult<LandingSectionDto?>(null);
            }
            public Task<LandingSectionDto> SaveAsync(string key, SaveLandingSectionRequest request, string actor, CancellationToken cancellationToken) =>
                throw SaveFailure ?? new NotSupportedException();
            public Task<IReadOnlyList<LandingSectionDto>> GetAllAsync(string actor, CancellationToken cancellationToken) => throw new NotSupportedException();
            public Task<LandingSectionDto> CreateAsync(SaveLandingSectionRequest request, string actor, CancellationToken cancellationToken) => throw new NotSupportedException();
            public Task PublishAsync(string key, string version, string actor, CancellationToken cancellationToken) => throw new NotSupportedException();
            public Task DeleteAsync(string key, string version, CancellationToken cancellationToken) => throw new NotSupportedException();
        }
    }
}
