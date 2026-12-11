using System.Diagnostics;
using System.Net;
using System.Text.Json;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;
using Static.Application;
using Static.Application.Common.Identity;
using Static.Application.Common.Interfaces;
using Static.Application.EndUser.Auth.Queries;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Static.Infrastructure.Persistence;
using Static.API.Middleware.ExceptionHandler;
using Static.MediatR.Behaviours.Performance;
using Static.MediatR.Behaviours.Tracing;
using Static.Results;
using Static.UserSession.CurrentUser.Service;

var context = new DefaultHttpContext();
context.Response.Body = new MemoryStream();
context.Request.Headers.Authorization = "Bearer secret";
context.Request.Headers.Cookie = "secret=credential";
context.Request.QueryString = new QueryString("?token=secret");
await ErrorResponseBuilder.CreateBuilder(HttpStatusCode.InternalServerError, "Failure")
    .AttachContext(context).IncludeHttpRequestInfo().EnableErrorDetails(true)
    .WriteToResponseAsync(default);
Require(context.Response.StatusCode == 500, "Errors must set HTTP status");
context.Response.Body.Position = 0;
var json = await new StreamReader(context.Response.Body).ReadToEndAsync();
Require(!json.Contains("secret"), "Request diagnostics must omit credentials");
Require(json.Contains("traceId"), "Errors must contain a correlation ID");

var validationContext = new DefaultHttpContext();
validationContext.Response.Body = new MemoryStream();
var handler = new ValidationExceptionHandler(new CaptureLogger<ValidationExceptionHandler>());
await handler.TryHandleAsync(validationContext,
    new ValidationException([new FluentValidation.Results.ValidationFailure("Password", "Invalid") { AttemptedValue = "secret" }]), default);
Require(validationContext.Response.StatusCode == 422, "Validation errors must return 422");
validationContext.Response.Body.Position = 0;
Require(!(await new StreamReader(validationContext.Response.Body).ReadToEndAsync()).Contains("secret"), "Validation diagnostics must omit attempted values");

var logger = new CaptureLogger<Request>();
var user = new CurrentUserService(new HttpContextAccessor { HttpContext = new DefaultHttpContext() });
var performance = new PerformanceBehaviour<Request, Result>(logger, user);
await performance.Handle(new Request(), async _ => { await Task.Delay(1100); return Result.Success(); }, default);
Require(logger.Messages.Any(x => x.Contains("Long Running")), "1100ms must trigger slow request logging");

using var listener = new ActivityListener { ShouldListenTo = source => source.Name == RequestTracing.SourceName,
    Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData };
ActivitySource.AddActivityListener(listener);
Activity? captured = null;
listener.ActivityStopped = activity => captured = activity;
var tracing = new TracingBehavior<Request, Result>();
await tracing.Handle(new Request(), _ => Task.FromResult(Result.Success()), default);
Require(captured?.Status == ActivityStatusCode.Ok, "Successful requests need a trace span");
using var cancelled = new CancellationTokenSource();
cancelled.Cancel();
try {
    await tracing.Handle(new Request(), token => { Require(token == cancelled.Token, "Cancellation must propagate"); throw new OperationCanceledException(token); }, cancelled.Token);
    throw new Exception("Expected cancellation");
} catch (OperationCanceledException) { }
// Model inspection does not connect to PostgreSQL or create a database.
using var database = new StaticDbContext(new DbContextOptionsBuilder<StaticDbContext>()
    .UseNpgsql("Host=localhost;Database=unused_model_check;Username=unused;Password=unused").Options);
Require(!database.Database.GetMigrations().Any(), "The starter must ship without inherited migrations");
var model = database.GetService<IDesignTimeModel>().Model;
var expectedEntities = new[] { "DefaultSetting", "User", "UserLoginAttempt", "UserNotification", "UserNotificationSocket" };
Require(model.GetEntityTypes().Select(entity => entity.ClrType.Name).Order().SequenceEqual(expectedEntities.Order()),
    "Only reusable identity/settings/notification models belong in the fresh starter");
Require(model.GetEntityTypes().All(entity => !entity.GetSeedData().Any()), "The starter model must contain no seed records");
var domainReferences = typeof(Static.Domain.Entities.User).Assembly.GetReferencedAssemblies().Select(reference => reference.Name ?? "").ToArray();
Require(!domainReferences.Any(name => name.StartsWith("Microsoft.EntityFrameworkCore") || name == "Static.Helper" || name == "Static.Identity"),
    "Domain must not load persistence or infrastructure helpers");
var applicationReferences = typeof(Static.Application.ConfigureServices).Assembly.GetReferencedAssemblies().Select(reference => reference.Name ?? "").ToArray();
Require(!applicationReferences.Any(name => name.StartsWith("Microsoft.EntityFrameworkCore") || name == "Static.EntityFrameworkCore" || name == "Static.Identity"),
    "Application must depend on ports rather than EF/Keycloak adapters");
var serviceCollection = new ServiceCollection();
serviceCollection.AddLogging();
serviceCollection.AddHttpContextAccessor();
serviceCollection.AddDistributedMemoryCache();
serviceCollection.AddApplicationServices();
var identityPort = new FakeIdentityPort();
var databasePort = new FakeDatabasePort();
serviceCollection.AddSingleton<IKeycloakService>(identityPort);
serviceCollection.AddSingleton<IStaticDbContext>(databasePort);
using var services = serviceCollection.BuildServiceProvider();
using var scope = services.CreateScope();
var queryResult = await scope.ServiceProvider.GetRequiredService<IMediator>().Send(new GetUserInfoQuery("test-token"));
Require(queryResult.IsSuccess && identityPort.Calls == 1, "Application query must execute using only its identity port");
Require(databasePort.Saves == 0, "A query must not commit the database");
Console.WriteLine("All regression checks passed.");

static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
sealed record Request : IRequest<Result>;
sealed class CaptureLogger<T> : ILogger<T>
{
    public List<string> Messages { get; } = [];
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel level) => true;
    public void Log<TState>(LogLevel level, EventId id, TState state, Exception? ex, Func<TState, Exception?, string> formatter) => Messages.Add(formatter(state, ex));
}

sealed class FakeDatabasePort : IStaticDbContext
{
    public int Saves { get; private set; }
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken) { Saves++; return Task.FromResult(0); }
}
sealed class FakeIdentityPort : IKeycloakService
{
    public int Calls { get; private set; }
    public Task<Dictionary<string, object>> GetUserInfoAsync(string accessToken, CancellationToken ct = default)
    { Calls++; return Task.FromResult(new Dictionary<string, object> { ["sub"] = "test-user" }); }
    public Task<TokenResponse> LoginAsync(string username, string password, CancellationToken ct = default) => throw new NotSupportedException();
    public Task LogoutAsync(string refreshToken, CancellationToken ct = default) => throw new NotSupportedException();
    public Task<TokenResponse> RefreshAsync(string refreshToken, CancellationToken ct = default) => throw new NotSupportedException();
    public Task<string> GetGoogleAuthUrlAsync(string redirectUri, CancellationToken ct = default) => throw new NotSupportedException();
    public Task<TokenResponse> ExchangeCodeAsync(string code, string redirectUri, CancellationToken ct = default) => throw new NotSupportedException();
}
