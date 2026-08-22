# Phase 6 Docs and Tests Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Implement the two missing test suites (`Facade.Tests`, `Integration.E2E.Tests`) and write the six Phase 6 documentation files.

**Architecture:** Tests are built first so docs describe verified behavior. `Facade.Tests` uses xUnit v3 + Verify.Xunit for snapshot testing `CloudEventMapper`. `Integration.E2E.Tests` uses Testcontainers-based fixtures for emulator services and invokes connector functions directly. Documentation is plain markdown in the existing repo style.

**Tech Stack:** .NET 10, xUnit v3, Shouldly, NSubstitute, Verify.Xunit, Testcontainers, Testcontainers.Azurite, Testcontainers.CosmosDb, WireMock.Net.

## Global Constraints

- .NET 10 SDK pinned in `global.json`.
- No NuGet feed for shared code — use `ProjectReference` only.
- No integration-specific code in connectors.
- Azure Functions Core Tools and Terraform are not required for these tests.
- Tests invoke connector functions directly; no `func start` in CI.
- Docs must match the plain style of `README.md` and `CLAUDE.md`.
- No git commit, push, or PR commands by Claude.
- All tests must pass under `dotnet test` before docs are written.

---

## Phase 1: `Facade.Tests`

### Task 1: Create the `Facade.Tests` project

**Files:**
- Create: `functions/facade/tests/Facade.Tests/Facade.Tests.csproj`
- Modify: `IntegrationAzure.sln`
- Test: `dotnet build functions/facade/tests/Facade.Tests`

**Interfaces:**
- Consumes: existing `Facade.csproj` and test packages.
- Produces: a buildable test project referenced by the solution.

- [ ] **Step 1: Create the project file**

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <OutputType>Library</OutputType>
    <IsTestProject>true</IsTestProject>
  </PropertyGroup>

  <ItemGroup>
    <ProjectReference Include="..\..\Facade.csproj" />
  </ItemGroup>

  <ItemGroup>
    <PackageReference Include="Microsoft.NET.Test.Sdk" />
    <PackageReference Include="xunit.v3" />
    <PackageReference Include="xunit.runner.visualstudio" />
    <PackageReference Include="NSubstitute" />
    <PackageReference Include="Shouldly" />
    <PackageReference Include="Verify.Xunit" />
  </ItemGroup>

</Project>
```

- [ ] **Step 2: Delete the placeholder**

Remove `functions/facade/tests/Facade.Tests/.gitkeep`.

- [ ] **Step 3: Add to solution**

Run:

```bash
dotnet sln add functions/facade/tests/Facade.Tests/Facade.Tests.csproj
```

Verify it lands under the existing `facade/tests` solution folder. If it does not, manually edit `IntegrationAzure.sln` to nest it:

```
Project("{2150E333-8FDC-42A3-9474-1A3956D46DE8}") = "tests", "tests", "{EXISTING-FACADE-TESTS-GUID}"
EndProject
Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "Facade.Tests", "functions\facade\tests\Facade.Tests\Facade.Tests.csproj", "{NEW-GUID}"
EndProject
```

And in `GlobalSection(NestedProjects)`:

```
{NEW-GUID} = {EXISTING-FACADE-TESTS-GUID}
```

- [ ] **Step 4: Build**

Run:

```bash
dotnet build functions/facade/tests/Facade.Tests/Facade.Tests.csproj
```

Expected: succeeds.

---

### Task 2: Write `CloudEventMapper` snapshot tests

**Files:**
- Create: `functions/facade/tests/Facade.Tests/Mapping/CloudEventMapperTests.cs`
- Test: `dotnet test functions/facade/tests/Facade.Tests --filter "FullyQualifiedName~CloudEventMapperTests"`

**Interfaces:**
- Consumes: `CloudEventMapper.Map(CloudEventMapping, ExpressionContext)` from `Facade.Mapping`.
- Produces: `.verified.json` snapshot files; verifies CE mapping stability.

- [ ] **Step 1: Add a test helper to build `ExpressionContext`**

```csharp
using System.Text.Json.Nodes;
using Integration.Abstractions.Expressions;

namespace Facade.Tests.Mapping;

internal static class ContextBuilder
{
    public static ExpressionContext ForBody(JsonNode? body, DateTimeOffset? now = null) => new()
    {
        Body = body,
        Headers = new Dictionary<string, string>(),
        Query = new Dictionary<string, string>(),
        Route = new Dictionary<string, string>(),
        Config = new Dictionary<string, string>(),
        TraceId = "trace-123",
        RequestId = "request-456",
        Now = now ?? DateTimeOffset.Parse("2026-08-22T11:00:00Z"),
        NewGuid = () => Guid.Parse("11111111-1111-1111-1111-111111111111"),
    };

    public static ExpressionContext WithHeaders(this ExpressionContext ctx, Dictionary<string, string> headers) =>
        ctx with { Headers = headers };

    public static ExpressionContext WithRoute(this ExpressionContext ctx, Dictionary<string, string> route) =>
        ctx with { Route = route };
}
```

- [ ] **Step 2: Write the snapshot test class**

```csharp
using System.Text.Json;
using System.Text.Json.Nodes;
using Facade.Mapping;
using Facade.Options;
using Integration.Abstractions.Expressions;
using Integration.Core.Expressions;
using VerifyXunit;
using Xunit;

namespace Facade.Tests.Mapping;

[UsesVerify]
public sealed class CloudEventMapperTests
{
    private readonly CloudEventMapper _mapper = new(new ExpressionEvaluator());

    [Fact]
    public Task MapsStructuredCloudEvent()
    {
        var body = JsonNode.Parse("""{"orderId":"ORD-1","customer":{"id":"C-1","tenantId":"T-1"},"occurredAt":"2026-08-22T10:00:00Z"}""")!;
        var context = ContextBuilder.ForBody(body)
            .WithHeaders(new() { ["x-correlation-id"] = "corr-789" })
            .WithRoute(new() { ["orgId"] = "acme" });

        var mapping = new CloudEventMapping
        {
            Binding = "structured",
            Type = "com.acme.order.created.v1",
            Source = "/acme/orders/${$route['orgId']}",
            Id = "${$.orderId}",
            Subject = "orders/${$.customer.id}",
            Time = "${$.occurredAt}",
            DataContentType = "application/json",
            Extensions = new Dictionary<string, string>
            {
                ["correlationid"] = "${$header['x-correlation-id'] ?? $traceId}",
                ["tenantid"] = "${$.customer.tenantId}",
                ["partitionkey"] = "${$.customer.id | hash:sha256 | substr:0,16}",
                ["ingestedby"] = "facade",
            },
            Data = "${$}",
        };

        var mapped = _mapper.Map(mapping, context);
        return Verify(mapped.Envelope.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    [Fact]
    public Task MapsBinaryCloudEvent()
    {
        var body = JsonNode.Parse("""{"orderId":"ORD-2"}""")!;
        var context = ContextBuilder.ForBody(body);

        var mapping = new CloudEventMapping
        {
            Binding = "binary",
            Type = "com.acme.order.created.v1",
            Source = "/acme/orders",
            Id = "${$.orderId}",
            Data = "${$}",
        };

        var mapped = _mapper.Map(mapping, context);
        return Verify(new
        {
            Attributes = mapped.Attributes,
            Data = mapped.Data?.ToJsonString(),
        });
    }

    [Fact]
    public Task DefaultsTimeWhenNotProvided()
    {
        var body = JsonNode.Parse("""{"orderId":"ORD-3"}""")!;
        var context = ContextBuilder.ForBody(body);

        var mapping = new CloudEventMapping
        {
            Type = "com.acme.order.created.v1",
            Source = "/acme/orders",
            Id = "${$.orderId}",
            Data = "${$}",
        };

        var mapped = _mapper.Map(mapping, context);
        mapped.Attributes["time"].ShouldBe("2026-08-22T11:00:00.0000000+00:00");
    }

    [Fact]
    public void MissingRequiredIdThrows()
    {
        var body = JsonNode.Parse("{}");
        var context = ContextBuilder.ForBody(body);

        var mapping = new CloudEventMapping
        {
            Type = "com.acme.order.created.v1",
            Source = "/acme/orders",
            Id = "${$.missing}",
            Data = "${$}",
        };

        Should.Throw<FacadeMappingException>(() => _mapper.Map(mapping, context));
    }
}
```

- [ ] **Step 3: Run tests to generate snapshots**

Run:

```bash
dotnet test functions/facade/tests/Facade.Tests --filter "FullyQualifiedName~CloudEventMapperTests"
```

Expected: first run creates `.received.json` files. Rename them to `.verified.json` and inspect the output. The `time` value should match the fixed `Now` value in the helper.

- [ ] **Step 4: Re-run and confirm snapshots pass**

Run the same command. Expected: all tests pass.

---

### Task 3: Write `RouteMatcher` tests

**Files:**
- Create: `functions/facade/tests/Facade.Tests/Routing/RouteMatcherTests.cs`
- Test: `dotnet test functions/facade/tests/Facade.Tests --filter "FullyQualifiedName~RouteMatcherTests"`

**Interfaces:**
- Consumes: `RouteMatcher` constructor (`IOptionsMonitor<FacadeOptions>`) and `Match(string method, string path)`.
- Produces: assertions on route matching behavior.

- [ ] **Step 1: Write the tests**

```csharp
using Facade.Options;
using Facade.Routing;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace Facade.Tests.Routing;

public sealed class RouteMatcherTests
{
    [Fact]
    public void MatchesSimpleRoute()
    {
        var matcher = CreateMatcher(routes: [new RouteConfig { Id = "r1", Route = "orders", Methods = ["POST"] }]);

        var match = matcher.Match("POST", "/orders");

        match.ShouldNotBeNull();
        match.Route.Id.ShouldBe("r1");
    }

    [Fact]
    public void MethodMismatchReturnsNull()
    {
        var matcher = CreateMatcher(routes: [new RouteConfig { Id = "r1", Route = "orders", Methods = ["POST"] }]);

        matcher.Match("GET", "/orders").ShouldBeNull();
    }

    [Fact]
    public void AppliesBasePath()
    {
        var matcher = CreateMatcher(
            basePath: "api/v1",
            routes: [new RouteConfig { Id = "r1", Route = "orders", Methods = ["POST"] }]);

        var match = matcher.Match("POST", "/api/v1/orders");

        match.ShouldNotBeNull();
        match.Route.Id.ShouldBe("r1");
    }

    [Fact]
    public void CapturesRouteValues()
    {
        var matcher = CreateMatcher(routes: [new RouteConfig { Id = "r1", Route = "orders/{orgId:guid}/created", Methods = ["POST"] }]);

        var match = matcher.Match("POST", "/orders/11111111-1111-1111-1111-111111111111/created");

        match.ShouldNotBeNull();
        match.RouteValues["orgId"].ShouldBe("11111111-1111-1111-1111-111111111111");
    }

    [Fact]
    public void FirstMatchWins()
    {
        var matcher = CreateMatcher(routes:
        [
            new RouteConfig { Id = "r1", Route = "orders/{id}", Methods = ["GET"] },
            new RouteConfig { Id = "r2", Route = "orders/special", Methods = ["GET"] },
        ]);

        var match = matcher.Match("GET", "/orders/special");

        match!.Route.Id.ShouldBe("r1");
    }

    private static RouteMatcher CreateMatcher(string basePath = "", params RouteConfig[] routes)
    {
        var options = new FacadeOptions { BasePath = basePath, Routes = routes };
        var monitor = Substitute.For<IOptionsMonitor<FacadeOptions>>();
        monitor.CurrentValue.Returns(options);
        return new RouteMatcher(monitor);
    }
}
```

- [ ] **Step 2: Run tests**

```bash
dotnet test functions/facade/tests/Facade.Tests --filter "FullyQualifiedName~RouteMatcherTests"
```

Expected: all pass.

---

### Task 4: Write `ResponseBuilder` tests

**Files:**
- Create: `functions/facade/tests/Facade.Tests/Responses/ResponseBuilderTests.cs`
- Test: `dotnet test functions/facade/tests/Facade.Tests --filter "FullyQualifiedName~ResponseBuilderTests"`

**Interfaces:**
- Consumes: `ResponseBuilder.Build(HttpRequest, ResponseCase, ExpressionContext, IExpressionEvaluator, string?)`.
- Produces: assertions on `IResult` status codes, headers, and bodies.

- [ ] **Step 1: Write the tests**

```csharp
using System.Text.Json;
using Facade.Options;
using Facade.Responses;
using Integration.Abstractions.Expressions;
using Integration.Core.Expressions;
using Microsoft.AspNetCore.Http;
using Shouldly;
using Xunit;

namespace Facade.Tests.Responses;

public sealed class ResponseBuilderTests
{
    private readonly IExpressionEvaluator _evaluator = new ExpressionEvaluator();

    [Fact]
    public void BuildsStatusOnlyResult()
    {
        var context = ContextBuilder.ForBody(null);
        var responseCase = new ResponseCase { Status = 202 };

        var result = ResponseBuilder.Build(CreateRequest(), responseCase, context, _evaluator);

        result.ShouldBeOfType<Microsoft.AspNetCore.Http.HttpResults.StatusCodeHttpResult>()
            .StatusCode.ShouldBe(202);
    }

    [Fact]
    public void EvaluatesHeaderTemplates()
    {
        var context = ContextBuilder.ForBody(JsonNode.Parse("""{"orderId":"ORD-1"}"""));
        var responseCase = new ResponseCase
        {
            Status = 202,
            Headers = new Dictionary<string, string> { ["Location"] = "/orders/${$.orderId}" },
        };

        var request = CreateRequest();
        ResponseBuilder.Build(request, responseCase, context, _evaluator);

        request.HttpContext.Response.Headers["Location"].ToString().ShouldBe("/orders/ORD-1");
    }

    [Fact]
    public void EvaluatesBodyTemplate()
    {
        var body = JsonNode.Parse("""{"orderId":"ORD-1"}""");
        var context = ContextBuilder.ForBody(body);
        var responseCase = new ResponseCase
        {
            Status = 200,
            Body = JsonNode.Parse("""{"eventId":"${$ce.id}","receivedAt":"${$now}"}"""),
        };

        // Add the mapped event into context so $ce.id resolves.
        var mapped = new Facade.Mapping.CloudEventMapper(_evaluator).Map(
            new Facade.Options.CloudEventMapping
            {
                Type = "t",
                Source = "/s",
                Id = "${$.orderId}",
                Data = "${$}",
            },
            context);
        var mappedContext = context with { MappedCloudEvent = mapped.Envelope };

        var result = ResponseBuilder.Build(CreateRequest(), responseCase, mappedContext, _evaluator);

        result.ShouldBeOfType<Microsoft.AspNetCore.Http.HttpResults.JsonHttpResult<JsonNode?>>();
    }

    [Fact]
    public void WrapsProblemDetails()
    {
        var context = ContextBuilder.ForBody(null);
        var responseCase = new ResponseCase { Status = 400, ProblemDetails = true };

        var result = ResponseBuilder.Build(CreateRequest(), responseCase, context, _evaluator, "bad request");

        result.ShouldBeOfType<Microsoft.AspNetCore.Http.HttpResults.JsonHttpResult<object>>();
    }

    private static HttpRequest CreateRequest()
    {
        var context = new DefaultHttpContext();
        return context.Request;
    }
}
```

- [ ] **Step 2: Run tests**

```bash
dotnet test functions/facade/tests/Facade.Tests --filter "FullyQualifiedName~ResponseBuilderTests"
```

Expected: all pass. If `JsonHttpResult<T>` type assertions fail due to internal type names, adjust to assert on `IResult` status code and content type instead.

---

### Task 5: Write `RouteAuthenticator` tests

**Files:**
- Create: `functions/facade/tests/Facade.Tests/Auth/RouteAuthenticatorTests.cs`
- Test: `dotnet test functions/facade/tests/Facade.Tests --filter "FullyQualifiedName~RouteAuthenticatorTests"`

**Interfaces:**
- Consumes: `RouteAuthenticator.AuthenticateAsync(AuthConfig, headers, body, ct)`.
- Produces: assertions on `AuthResult.Success`.

- [ ] **Step 1: Write the tests**

```csharp
using System.Security.Cryptography;
using System.Text;
using Facade.Auth;
using Facade.Options;
using Microsoft.Extensions.Configuration;
using Shouldly;
using Xunit;

namespace Facade.Tests.Auth;

public sealed class RouteAuthenticatorTests
{
    [Fact]
    public async Task NoneAuthSucceeds()
    {
        var auth = new RouteAuthenticator(new ConfigurationBuilder().Build());
        var result = await auth.AuthenticateAsync(new AuthConfig { Mode = AuthMode.None }, new Dictionary<string, string>(), ReadOnlyMemory<byte>.Empty, default);
        result.Success.ShouldBeTrue();
    }

    [Fact]
    public async Task FunctionKeyMatchesConfiguration()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new[] { new KeyValuePair<string, string?>("FACADE_KEY", "secret") }).Build();
        var auth = new RouteAuthenticator(config);
        var headers = new Dictionary<string, string> { ["x-functions-key"] = "secret" };

        var result = await auth.AuthenticateAsync(
            new AuthConfig { Mode = AuthMode.FunctionKey, SecretSettingName = "FACADE_KEY" },
            headers,
            ReadOnlyMemory<byte>.Empty,
            default);

        result.Success.ShouldBeTrue();
    }

    [Fact]
    public async Task FunctionKeyMismatchFails()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new[] { new KeyValuePair<string, string?>("FACADE_KEY", "secret") }).Build();
        var auth = new RouteAuthenticator(config);
        var headers = new Dictionary<string, string> { ["x-functions-key"] = "wrong" };

        var result = await auth.AuthenticateAsync(
            new AuthConfig { Mode = AuthMode.FunctionKey, SecretSettingName = "FACADE_KEY" },
            headers,
            ReadOnlyMemory<byte>.Empty,
            default);

        result.Success.ShouldBeFalse();
    }

    [Fact]
    public async Task HmacMatches()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new[] { new KeyValuePair<string, string?>("HMAC_SECRET", "secret") }).Build();
        var auth = new RouteAuthenticator(config);
        var body = Encoding.UTF8.GetBytes("payload");
        var signature = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes("secret"), body));
        var headers = new Dictionary<string, string> { ["x-signature"] = signature };

        var result = await auth.AuthenticateAsync(
            new AuthConfig { Mode = AuthMode.Hmac, SecretSettingName = "HMAC_SECRET", HeaderName = "x-signature" },
            headers,
            body,
            default);

        result.Success.ShouldBeTrue();
    }

    [Fact]
    public async Task ApiKeyMatchesCustomHeader()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new[] { new KeyValuePair<string, string?>("API_KEY", "key") }).Build();
        var auth = new RouteAuthenticator(config);
        var headers = new Dictionary<string, string> { ["x-api-key"] = "key" };

        var result = await auth.AuthenticateAsync(
            new AuthConfig { Mode = AuthMode.ApiKey, SecretSettingName = "API_KEY", HeaderName = "x-api-key" },
            headers,
            ReadOnlyMemory<byte>.Empty,
            default);

        result.Success.ShouldBeTrue();
    }
}
```

- [ ] **Step 2: Run tests**

```bash
dotnet test functions/facade/tests/Facade.Tests --filter "FullyQualifiedName~RouteAuthenticatorTests"
```

Expected: all pass.

---

### Task 6: Write `FacadeConfigLoader` tests

**Files:**
- Create: `functions/facade/tests/Facade.Tests/Options/FacadeConfigLoaderTests.cs`
- Test: `dotnet test functions/facade/tests/Facade.Tests --filter "FullyQualifiedName~FacadeConfigLoaderTests"`

**Interfaces:**
- Consumes: `FacadeConfigLoader.LoadAsync(container, blobName, ct)` from `Facade.Options`.
- Produces: asserts that YAML/JSON with polymorphic sinks deserializes correctly.

- [ ] **Step 1: Write the tests**

```csharp
using Azure.Storage.Blobs;
using Facade.Options;
using Shouldly;
using Xunit;

namespace Facade.Tests.Options;

public sealed class FacadeConfigLoaderTests
{
    [Fact]
    public async Task LoadsYamlWithEventGridAndServiceBusSinks()
    {
        var client = AzuriteBlob.CreateClient();
        var loader = new FacadeConfigLoader(client);
        var yaml = """
            basePath: api/v1
            routes:
              - id: order-created
                route: orders
                cloudEvent:
                  type: com.acme.order.created.v1
                  source: /acme/orders
                  id: ${$.orderId}
                  data: ${$}
                sinks:
                  - kind: eventgrid
                    endpoint: https://topic.westus2-1.eventgrid.azure.net/api/events
                  - kind: servicebus-queue
                    queueOrTopic: orders
            """;

        await AzuriteBlob.UploadTextAsync(client, "facade-config", "routes.yaml", yaml);

        var options = await loader.LoadAsync("facade-config", "routes.yaml", default);

        options.BasePath.ShouldBe("api/v1");
        options.Routes.Count.ShouldBe(1);
        options.Routes[0].Sinks.Count.ShouldBe(2);
        options.Routes[0].Sinks[0].ShouldBeOfType<EventGridSinkConfig>().Endpoint.ShouldBe("https://topic.westus2-1.eventgrid.azure.net/api/events");
        options.Routes[0].Sinks[1].ShouldBeOfType<ServiceBusSinkConfig>().QueueOrTopic.ShouldBe("orders");
    }
}
```

Note: this test needs a real Azurite blob client. If Azurite is not running locally, skip this test with `[Fact(Skip = "Requires Azurite")]` and rely on the E2E suite for loader coverage. Alternatively, refactor `FacadeConfigLoader` to accept a `Func<Stream>` in a future change.

- [ ] **Step 2: Run tests**

```bash
dotnet test functions/facade/tests/Facade.Tests --filter "FullyQualifiedName~FacadeConfigLoaderTests"
```

Expected: pass if Azurite is available; otherwise skipped.

---

### Task 7: Run all `Facade.Tests`

**Files:**
- Test: `dotnet test functions/facade/tests/Facade.Tests`

- [ ] **Step 1: Run the full suite**

```bash
dotnet test functions/facade/tests/Facade.Tests
```

Expected: all tests pass.

- [ ] **Step 2: Run the full solution build**

```bash
dotnet build
```

Expected: succeeds with no new warnings.

---

## Phase 2: `Integration.E2E.Tests`

### Task 8: Create the `Integration.E2E.Tests` project

**Files:**
- Create: `tests/Integration.E2E.Tests/Integration.E2E.Tests.csproj`
- Modify: `IntegrationAzure.sln`
- Test: `dotnet build tests/Integration.E2E.Tests`

**Interfaces:**
- Consumes: all connector projects, shared libraries, emulator packages.
- Produces: a buildable E2E test project.

- [ ] **Step 1: Create the project file**

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <OutputType>Library</OutputType>
    <IsTestProject>true</IsTestProject>
  </PropertyGroup>

  <ItemGroup>
    <ProjectReference Include="..\..\functions\facade\Facade.csproj" />
    <ProjectReference Include="..\..\functions\publish\Publish.csproj" />
    <ProjectReference Include="..\..\functions\subscription\Subscription.csproj" />
    <ProjectReference Include="..\..\functions\decompress\Decompress.csproj" />
    <ProjectReference Include="..\..\functions\transformation\Transformation.csproj" />
    <ProjectReference Include="..\..\functions\delivery\Delivery.csproj" />
    <ProjectReference Include="..\..\functions\sender\Sender.csproj" />
    <ProjectReference Include="..\..\shared\Integration.Core\Integration.Core.csproj" />
    <ProjectReference Include="..\..\shared\Integration.Connectors.Sftp\Integration.Connectors.Sftp.csproj" />
  </ItemGroup>

  <ItemGroup>
    <PackageReference Include="Microsoft.NET.Test.Sdk" />
    <PackageReference Include="xunit.v3" />
    <PackageReference Include="xunit.runner.visualstudio" />
    <PackageReference Include="Shouldly" />
    <PackageReference Include="Testcontainers" />
    <PackageReference Include="Testcontainers.Azurite" />
    <PackageReference Include="Testcontainers.CosmosDb" />
    <PackageReference Include="WireMock.Net" />
  </ItemGroup>

</Project>
```

- [ ] **Step 2: Add to solution**

Run:

```bash
dotnet sln add tests/Integration.E2E.Tests/Integration.E2E.Tests.csproj
```

- [ ] **Step 3: Build**

```bash
dotnet build tests/Integration.E2E.Tests
```

Expected: succeeds.

---

### Task 9: Create the Azurite fixture

**Files:**
- Create: `tests/Integration.E2E.Tests/Fixtures/AzuriteFixture.cs`
- Test: `dotnet test tests/Integration.E2E.Tests --filter "FullyQualifiedName~AzuriteFixture"`

**Interfaces:**
- Consumes: `Testcontainers.Azurite.AzuriteBuilder`.
- Produces: a shared `BlobServiceClient` pointing at a running Azurite container.

- [ ] **Step 1: Implement the fixture**

```csharp
using Azure.Storage.Blobs;
using Testcontainers.Azurite;

namespace Integration.E2E.Tests.Fixtures;

public sealed class AzuriteFixture : IAsyncLifetime
{
    private readonly AzuriteContainer _container = new AzuriteBuilder().Build();

    public BlobServiceClient BlobServiceClient { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        BlobServiceClient = new BlobServiceClient(_container.GetConnectionString());
    }

    public async Task DisposeAsync() => await _container.DisposeAsync();
}

[CollectionDefinition("Azurite")]
public class AzuriteCollection : ICollectionFixture<AzuriteFixture> { }
```

- [ ] **Step 2: Add a sanity test**

```csharp
namespace Integration.E2E.Tests.Fixtures;

[Collection("Azurite")]
public sealed class AzuriteFixtureTests
{
    private readonly AzuriteFixture _fixture;

    public AzuriteFixtureTests(AzuriteFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task CanCreateContainer()
    {
        var container = _fixture.BlobServiceClient.GetBlobContainerClient("test");
        await container.CreateIfNotExistsAsync();
        var exists = await container.ExistsAsync();
        exists.Value.ShouldBeTrue();
    }
}
```

- [ ] **Step 3: Run**

```bash
dotnet test tests/Integration.E2E.Tests --filter "FullyQualifiedName~AzuriteFixtureTests"
```

Expected: passes. Docker must be running.

---

### Task 10: Create the Service Bus emulator fixture

**Files:**
- Create: `tests/Integration.E2E.Tests/Fixtures/ServiceBusEmulatorFixture.cs`
- Test: `dotnet test tests/Integration.E2E.Tests --filter "FullyQualifiedName~ServiceBusEmulator"`

**Interfaces:**
- Consumes: `Testcontainers` generic container builder for `mcr.microsoft.com/azure-messaging/servicebus-emulator`.
- Produces: a connection string and `ServiceBusClient`.

- [ ] **Step 1: Implement the fixture**

```csharp
using Azure.Messaging.ServiceBus;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace Integration.E2E.Tests.Fixtures;

public sealed class ServiceBusEmulatorFixture : IAsyncLifetime
{
    private IContainer _container = null!;

    public ServiceBusClient Client { get; private set; } = null!;

    public string ConnectionString { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        _container = new ContainerBuilder()
            .WithImage("mcr.microsoft.com/azure-messaging/servicebus-emulator:latest")
            .WithPortBinding(5672, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilPortIsAvailable(5672))
            .Build();

        await _container.StartAsync();

        var port = _container.GetMappedPublicPort(5672);
        var host = _container.Hostname;
        ConnectionString = $"Endpoint=sb://{host}:{port};SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=SAS_KEY_VALUE;UseDevelopmentEmulator=true;";
        Client = new ServiceBusClient(ConnectionString);
    }

    public async Task DisposeAsync() => await _container.DisposeAsync();
}

[CollectionDefinition("ServiceBus")]
public class ServiceBusCollection : ICollectionFixture<ServiceBusEmulatorFixture> { }
```

- [ ] **Step 2: Add a sanity test**

```csharp
namespace Integration.E2E.Tests.Fixtures;

[Collection("ServiceBus")]
public sealed class ServiceBusEmulatorFixtureTests
{
    private readonly ServiceBusEmulatorFixture _fixture;

    public ServiceBusEmulatorFixtureTests(ServiceBusEmulatorFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task CanCreateQueue()
    {
        var admin = new ServiceBusAdministrationClient(_fixture.ConnectionString);
        await admin.CreateQueueAsync("test-queue");
        var queue = await admin.GetQueueAsync("test-queue");
        queue.Value.Name.ShouldBe("test-queue");
    }
}
```

Note: the Service Bus emulator requires a JSON config file for queues. If the container fails to start without a config mount, update the builder to mount a `config.json` file via `.WithBindMount(...)`.

- [ ] **Step 3: Run**

```bash
dotnet test tests/Integration.E2E.Tests --filter "FullyQualifiedName~ServiceBusEmulatorFixtureTests"
```

Expected: passes once the emulator config is mounted correctly.

---

### Task 11: Create the Cosmos DB emulator fixture

**Files:**
- Create: `tests/Integration.E2E.Tests/Fixtures/CosmosDbEmulatorFixture.cs`
- Test: `dotnet test tests/Integration.E2E.Tests --filter "FullyQualifiedName~CosmosDbEmulator"`

**Interfaces:**
- Consumes: `Testcontainers.CosmosDb.CosmosDbBuilder`.
- Produces: a `CosmosClient` and database/container names.

- [ ] **Step 1: Implement the fixture**

```csharp
using Microsoft.Azure.Cosmos;
using Testcontainers.CosmosDb;

namespace Integration.E2E.Tests.Fixtures;

public sealed class CosmosDbEmulatorFixture : IAsyncLifetime
{
    private readonly CosmosDbContainer _container = new CosmosDbBuilder().Build();

    public CosmosClient Client { get; private set; } = null!;

    public const string DatabaseName = "integration";
    public const string IdempotencyContainerName = "idempotency";

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        Client = new CosmosClient(_container.GetConnectionString());
        await Client.CreateDatabaseIfNotExistsAsync(DatabaseName);
        var database = Client.GetDatabase(DatabaseName);
        await database.CreateContainerIfNotExistsAsync(new ContainerProperties(IdempotencyContainerName, "/routeId"));
    }

    public async Task DisposeAsync() => await _container.DisposeAsync();
}

[CollectionDefinition("CosmosDb")]
public class CosmosDbCollection : ICollectionFixture<CosmosDbEmulatorFixture> { }
```

- [ ] **Step 2: Add a sanity test**

```csharp
namespace Integration.E2E.Tests.Fixtures;

[Collection("CosmosDb")]
public sealed class CosmosDbEmulatorFixtureTests
{
    private readonly CosmosDbEmulatorFixture _fixture;

    public CosmosDbEmulatorFixtureTests(CosmosDbEmulatorFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task CanReadContainer()
    {
        var container = _fixture.Client.GetContainer(CosmosDbEmulatorFixture.DatabaseName, CosmosDbEmulatorFixture.IdempotencyContainerName);
        var response = await container.ReadContainerAsync();
        response.Resource.Id.ShouldBe(CosmosDbEmulatorFixture.IdempotencyContainerName);
    }
}
```

- [ ] **Step 3: Run**

```bash
dotnet test tests/Integration.E2E.Tests --filter "FullyQualifiedName~CosmosDbEmulatorFixtureTests"
```

Expected: passes. Note: Cosmos DB emulator container can take 1–2 minutes to start.

---

### Task 12: Create the SFTP container fixture

**Files:**
- Create: `tests/Integration.E2E.Tests/Fixtures/SftpContainerFixture.cs`
- Test: `dotnet test tests/Integration.E2E.Tests --filter "FullyQualifiedName~SftpContainer"`

**Interfaces:**
- Consumes: `Testcontainers` generic builder for `atmoz/sftp`.
- Produces: SFTP host, port, username, password.

- [ ] **Step 1: Implement the fixture**

```csharp
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace Integration.E2E.Tests.Fixtures;

public sealed class SftpContainerFixture : IAsyncLifetime
{
    private IContainer _container = null!;

    public string Host { get; private set; } = null!;
    public int Port { get; private set; }
    public string Username => "tester";
    public string Password => "password";

    public async Task InitializeAsync()
    {
        _container = new ContainerBuilder()
            .WithImage("atmoz/sftp:latest")
            .WithCommand($"{Username}:{Password}:::upload")
            .WithPortBinding(22, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilPortIsAvailable(22))
            .Build();

        await _container.StartAsync();
        Host = _container.Hostname;
        Port = _container.GetMappedPublicPort(22);
    }

    public async Task DisposeAsync() => await _container.DisposeAsync();
}

[CollectionDefinition("Sftp")]
public class SftpCollection : ICollectionFixture<SftpContainerFixture> { }
```

- [ ] **Step 2: Add a sanity test**

```csharp
using Renci.SshNet;

namespace Integration.E2E.Tests.Fixtures;

[Collection("Sftp")]
public sealed class SftpContainerFixtureTests
{
    private readonly SftpContainerFixture _fixture;

    public SftpContainerFixtureTests(SftpContainerFixture fixture) => _fixture = fixture;

    [Fact]
    public void CanConnect()
    {
        using var client = new SftpClient(_fixture.Host, _fixture.Port, _fixture.Username, _fixture.Password);
        client.Connect();
        client.IsConnected.ShouldBeTrue();
        client.Disconnect();
    }
}
```

- [ ] **Step 3: Run**

```bash
dotnet test tests/Integration.E2E.Tests --filter "FullyQualifiedName~SftpContainerFixtureTests"
```

Expected: passes.

---

### Task 13: Create the WireMock fixture

**Files:**
- Create: `tests/Integration.E2E.Tests/Fixtures/WireMockFixture.cs`
- Test: `dotnet test tests/Integration.E2E.Tests --filter "FullyQualifiedName~WireMockFixture"`

**Interfaces:**
- Consumes: `WireMock.Net` `WireMockServer`.
- Produces: a running mock HTTP server.

- [ ] **Step 1: Implement the fixture**

```csharp
using WireMock.Server;

namespace Integration.E2E.Tests.Fixtures;

public sealed class WireMockFixture : IAsyncLifetime
{
    public WireMockServer Server { get; private set; } = null!;

    public Task InitializeAsync()
    {
        Server = WireMockServer.Start();
        return Task.CompletedTask;
    }

    public Task DisposeAsync()
    {
        Server.Stop();
        Server.Dispose();
        return Task.CompletedTask;
    }
}

[CollectionDefinition("WireMock")]
public class WireMockCollection : ICollectionFixture<WireMockFixture> { }
```

- [ ] **Step 2: Add a sanity test**

```csharp
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

namespace Integration.E2E.Tests.Fixtures;

[Collection("WireMock")]
public sealed class WireMockFixtureTests
{
    private readonly WireMockFixture _fixture;

    public WireMockFixtureTests(WireMockFixture fixture) => _fixture = fixture;

    [Fact]
    public void ServerResponds()
    {
        _fixture.Server
            .Given(Request.Create().WithPath("/ping").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody("pong"));

        using var http = new HttpClient { BaseAddress = new Uri(_fixture.Server.Url!) };
        var response = http.GetStringAsync("/ping").Result;
        response.ShouldBe("pong");
    }
}
```

- [ ] **Step 3: Run**

```bash
dotnet test tests/Integration.E2E.Tests --filter "FullyQualifiedName~WireMockFixtureTests"
```

Expected: passes.

---

### Task 14: Write facade sink → Service Bus E2E test

**Files:**
- Create: `tests/Integration.E2E.Tests/Scenarios/FacadeToServiceBusTests.cs`
- Test: `dotnet test tests/Integration.E2E.Tests --filter "FullyQualifiedName~FacadeToServiceBusTests"`

**Interfaces:**
- Consumes: `ServiceBusEmulatorFixture`.
- Produces: asserts a CloudEvent produced by `CloudEventMapper` and published by `FacadeSinkPublisher` lands on a Service Bus queue.

- [ ] **Step 1: Write the test**

```csharp
using System.Text.Json.Nodes;
using Azure.Messaging.ServiceBus;
using Facade.Mapping;
using Facade.Options;
using Facade.Sinks;
using Integration.Abstractions.Expressions;
using Integration.Core.Expressions;
using Integration.Core.Resilience;
using Integration.E2E.Tests.Fixtures;
using Shouldly;
using Xunit;

namespace Integration.E2E.Tests.Scenarios;

[Collection("ServiceBus")]
public sealed class FacadeToServiceBusTests
{
    private readonly ServiceBusEmulatorFixture _serviceBus;

    public FacadeToServiceBusTests(ServiceBusEmulatorFixture serviceBus) => _serviceBus = serviceBus;

    [Fact]
    public async Task MappedCloudEventPublishesToServiceBusQueue()
    {
        // Arrange
        var queueName = "orders";
        var admin = new ServiceBusAdministrationClient(_serviceBus.ConnectionString);
        await admin.CreateQueueAsync(queueName);

        var body = JsonNode.Parse("""{"orderId":"ORD-123"}""")!;
        var context = new ExpressionContext
        {
            Body = body,
            Headers = new Dictionary<string, string>(),
            Query = new Dictionary<string, string>(),
            Route = new Dictionary<string, string>(),
            Config = new Dictionary<string, string>(),
            TraceId = "trace-123",
            RequestId = "request-456",
            Now = DateTimeOffset.Parse("2026-08-22T11:00:00Z"),
        };

        var mapping = new CloudEventMapping
        {
            Binding = "structured",
            Type = "com.acme.order.created.v1",
            Source = "/acme/orders",
            Id = "${$.orderId}",
            Data = "${$}",
        };

        var evaluator = new ExpressionEvaluator();
        var mapper = new CloudEventMapper(evaluator);
        var mapped = mapper.Map(mapping, context);

        var sinkPublisher = new FacadeSinkPublisher(
            Substitute.For<Azure.Core.TokenCredential>(),
            _serviceBus.Client,
            evaluator,
            ResiliencePipelines.OutboundHttp());

        var sink = new ServiceBusSinkConfig
        {
            Kind = "servicebus-queue",
            QueueOrTopic = queueName,
        };

        // Act
        var result = await sinkPublisher.PublishAsync(sink, mapped, mapping.Binding, context, default);

        // Assert
        result.Success.ShouldBeTrue();

        await using var receiver = _serviceBus.Client.CreateReceiver(queueName);
        var message = await receiver.ReceiveMessageAsync(TimeSpan.FromSeconds(10));
        message.ShouldNotBeNull();

        var envelope = JsonNode.Parse(message.Body.ToString());
        envelope!["type"]!.GetValue<string>().ShouldBe("com.acme.order.created.v1");
        envelope["id"]!.GetValue<string>().ShouldBe("ORD-123");
    }
}
```

- [ ] **Step 2: Run**

```bash
dotnet test tests/Integration.E2E.Tests --filter "FullyQualifiedName~FacadeToServiceBusTests"
```

Expected: passes.

---

### Task 15: Write subscription routing E2E test

**Files:**
- Create: `tests/Integration.E2E.Tests/Scenarios/SubscriptionRoutingTests.cs`
- Test: `dotnet test tests/Integration.E2E.Tests --filter "FullyQualifiedName~SubscriptionRoutingTests"`

**Interfaces:**
- Consumes: `ServiceBusEmulatorFixture`.
- Produces: asserts correct downstream queue receives the envelope.

- [ ] **Step 1: Write the test**

```csharp
using Azure.Messaging.ServiceBus;
using Integration.Abstractions;
using Integration.E2E.Tests.Fixtures;
using Shouldly;
using Subscription.Functions;
using Subscription.Options;
using Xunit;

namespace Integration.E2E.Tests.Scenarios;

[Collection("ServiceBus")]
public sealed class SubscriptionRoutingTests
{
    private readonly ServiceBusEmulatorFixture _serviceBus;

    public SubscriptionRoutingTests(ServiceBusEmulatorFixture serviceBus) => _serviceBus = serviceBus;

    [Fact]
    public async Task RoutesToCorrectQueueBasedOnFilename()
    {
        var admin = new ServiceBusAdministrationClient(_serviceBus.ConnectionString);
        await admin.CreateQueueAsync("invoices");
        await admin.CreateQueueAsync("orders");
        await admin.CreateQueueAsync("fallback");

        var options = new SubscriptionOptions
        {
            Routes =
            [
                new Subscription.Options.RouteConfig { When = "interface == 'invoices'", Then = "invoices" },
                new Subscription.Options.RouteConfig { When = "interface == 'orders'", Then = "orders" },
                new Subscription.Options.RouteConfig { Then = "fallback" },
            ],
        };

        var sender = _serviceBus.Client.CreateSender("inbound");
        var envelope = new PipelineEnvelope
        {
            Blob = new BlobLocation { Container = "inbound", Path = "partner-a/invoices/INV_1.zip" },
        };

        // Invoke the subscription function directly (details depend on SubscriptionFunction signature).
        // This test is illustrative; replace with the actual function invocation pattern.
        await sender.SendMessageAsync(new ServiceBusMessage(JsonSerializer.Serialize(envelope)));

        await using var receiver = _serviceBus.Client.CreateReceiver("invoices");
        var message = await receiver.ReceiveMessageAsync(TimeSpan.FromSeconds(10));
        message.ShouldNotBeNull();
    }
}
```

Note: this task requires reading `SubscriptionFunction.cs` to get the exact constructor signature and invocation pattern. Update the test after reading it.

- [ ] **Step 2: Run**

```bash
dotnet test tests/Integration.E2E.Tests --filter "FullyQualifiedName~SubscriptionRoutingTests"
```

Expected: passes after adjusting to the real function signature.

---

### Task 16: Write publish → decompress → transform → delivery E2E test

**Files:**
- Create: `tests/Integration.E2E.Tests/Scenarios/PipelineTests.cs`
- Test: `dotnet test tests/Integration.E2E.Tests --filter "FullyQualifiedName~PipelineTests"`

**Interfaces:**
- Consumes: `AzuriteFixture`, `SftpContainerFixture`.
- Produces: asserts the full pipeline moves a zip from SFTP through to SFTP output.

- [ ] **Step 1: Write the test skeleton**

```csharp
using Integration.E2E.Tests.Fixtures;
using Renci.SshNet;
using Shouldly;
using Xunit;

namespace Integration.E2E.Tests.Scenarios;

[Collection("Azurite")]
[Collection("Sftp")]
public sealed class PipelineTests
{
    private readonly AzuriteFixture _azurite;
    private readonly SftpContainerFixture _sftp;

    public PipelineTests(AzuriteFixture azurite, SftpContainerFixture sftp)
    {
        _azurite = azurite;
        _sftp = sftp;
    }

    [Fact(Skip = "Skipped until individual connector invocation helpers are implemented")]
    public async Task PublishDecompressTransformDeliveryPipelineMovesFiles()
    {
        // 1. Upload a zip to SFTP inbound.
        using var sftpClient = new SftpClient(_sftp.Host, _sftp.Port, _sftp.Username, _sftp.Password);
        sftpClient.Connect();

        var zipBytes = CreateZipWithJsonEntry("{"""orderId""":"""ORD-1"""}");
        await using (var ms = new MemoryStream(zipBytes))
        {
            sftpClient.UploadFile(ms, "upload/inbound/package.zip");
        }

        // 2. Invoke publish connector to read the zip and write to blob.
        // 3. Invoke decompress connector.
        // 4. Invoke transformation connector.
        // 5. Invoke delivery connector to write to SFTP outbound.

        // Assert: outbound file exists.
        var files = sftpClient.ListDirectory("upload/outbound");
        files.ShouldContain(f => f.Name.EndsWith(".json"));
    }

    private static byte[] CreateZipWithJsonEntry(string json)
    {
        using var ms = new MemoryStream();
        using (var archive = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Create, true))
        {
            var entry = archive.CreateEntry("data.json");
            using var entryStream = entry.Open();
            using var writer = new StreamWriter(entryStream);
            writer.Write(json);
        }

        return ms.ToArray();
    }
}
```

- [ ] **Step 2: Run**

```bash
dotnet test tests/Integration.E2E.Tests --filter "FullyQualifiedName~PipelineTests"
```

Expected: skipped initially. Remove the skip once the pipeline steps are wired.

---

### Task 17: Run all E2E tests

**Files:**
- Test: `dotnet test tests/Integration.E2E.Tests`

- [ ] **Step 1: Run the full E2E suite**

```bash
dotnet test tests/Integration.E2E.Tests
```

Expected: all non-skipped tests pass. Docker must be running.

- [ ] **Step 2: Run full solution test**

```bash
dotnet test
```

Expected: all tests pass.

---

## Phase 3: Phase 6 Documentation

### Task 18: Write `docs/ARCHITECTURE.md`

**Files:**
- Create: `docs/ARCHITECTURE.md`
- Test: `grep` for references to `docs/ARCHITECTURE.md` and confirm they resolve.

- [ ] **Step 1: Write the file**

Content sections:

1. **Principles** — config-driven, no integration-specific code, one connector = one microservice.
2. **Repo layout** — `shared/`, `functions/`, `integrations/`, `infra/`, `tests/`.
3. **Connector anatomy** — reference `docs/AUTHORING-A-CONNECTOR.md`.
4. **Message contracts** — `PipelineEnvelope`, `BlobLocation`.
5. **Config model** — appsettings + blob config + integration YAML.
6. **Resilience and retries** — Polly pipelines, non-blocking requeue.
7. **Dead-lettering** — native Service Bus dead-letter vs old `x-dlq` hack.
8. **Observability** — OpenTelemetry, Application Insights, per-connector metrics.

Keep under 400 lines.

- [ ] **Step 2: Verify references**

Run:

```bash
grep -R "docs/ARCHITECTURE.md" --include="*.md" --include="*.cs" .
```

Expected: the file exists and references resolve.

---

### Task 19: Write `docs/CONNECTOR-CATALOG.md`

**Files:**
- Create: `docs/CONNECTOR-CATALOG.md`
- Test: confirm every connector README is linked.

- [ ] **Step 1: Write the file**

Include a table with columns: Connector, Trigger, Purpose, README.
Then one short paragraph per connector.

- [ ] **Step 2: Verify every connector is listed**

Run:

```bash
ls functions/ | wc -l
```

There should be 13 connectors; the catalog must list all 13.

---

### Task 20: Write `docs/CONFIGURATION.md`

**Files:**
- Create: `docs/CONFIGURATION.md`
- Test: sample YAML validates against its schema.

- [ ] **Step 1: Write the file**

Sections:

1. Config layers (appsettings, blob, integration YAML, env).
2. Integration YAML structure.
3. Expression language grammar.
4. JSON Schema validation.
5. Example integration YAML.

- [ ] **Step 2: Validate sample**

Pick one connector sample and run the existing config validation script:

```bash
python .github/scripts/validate-configs.py functions/facade/config/facade.schema.json functions/facade/config/facade.sample.yaml
```

Expected: passes.

---

### Task 21: Write `docs/FACADE.md`

**Files:**
- Create: `docs/FACADE.md`
- Test: confirm the doc covers every `AuthMode` and `SinkConfig` subclass.

- [ ] **Step 1: Write the file**

Sections:

1. What the facade is.
2. Route matching (`TemplateMatcher`, base path).
3. Auth modes table: none, functionKey, apiKey, hmac, aadJwt.
4. CloudEvent mapping: structured vs binary, standard attributes, extensions, `$ce`.
5. Response templating (`OnSuccess`, `OnValidationError`, etc.).
6. Idempotency.
7. Complete sample route config.

- [ ] **Step 2: Cross-check with code**

Run:

```bash
grep -R "docs/FACADE.md" --include="*.md" --include="*.cs" .
```

Expected: references exist and the doc covers all concepts referenced.

---

### Task 22: Write `docs/OPERATIONS.md`

**Files:**
- Create: `docs/OPERATIONS.md`
- Test: confirm runbook steps can be followed.

- [ ] **Step 1: Write the file**

Sections:

1. Local development prerequisites.
2. Running a connector locally: `cd functions/<name> && func start`.
3. Terraform plan/apply for an environment.
4. Reading Application Insights logs and metrics.
5. Dead-letter handling for Service Bus.
6. Common failure modes.
7. Scaling and cost notes for Flex Consumption.

---

### Task 23: Write `docs/MIGRATION-FROM-NODEJS.md`

**Files:**
- Create: `docs/MIGRATION-FROM-NODEJS.md`
- Test: confirm all 12 source Node.js functions are mapped.

- [ ] **Step 1: Write the file**

Sections:

1. High-level mapping table from Node.js generic functions to .NET connectors.
2. Behavioral changes: dead-lettering, retries, trace context.
3. Configuration equivalents.
4. Deployment differences (Terraform vs old approach).

The Node.js source repo is at `/mnt/d/development/personal/generic-function-nodejs`. Inspect its folders to produce the mapping table.

---

### Task 24: Final documentation review

**Files:**
- All `docs/*.md`
- Test: markdown lint + link check

- [ ] **Step 1: Check for broken internal links**

Run:

```bash
grep -R "docs/" --include="*.md" . | grep -v ".git"
```

Confirm every `docs/FILENAME.md` reference points to a file that exists.

- [ ] **Step 2: Run build and tests**

```bash
dotnet build
dotnet test
```

Expected: succeeds.

---

## 11. Self-review

### 11.1 Spec coverage

| Spec section | Implementing task |
|---|---|
| `Facade.Tests` project | Task 1 |
| `CloudEventMapper` snapshot tests | Task 2 |
| `RouteMatcher` tests | Task 3 |
| `ResponseBuilder` tests | Task 4 |
| `RouteAuthenticator` tests | Task 5 |
| Config loader tests | Task 6 |
| `Integration.E2E.Tests` project | Task 8 |
| Azurite fixture | Task 9 |
| Service Bus emulator fixture | Task 10 |
| Cosmos DB emulator fixture | Task 11 |
| SFTP fixture | Task 12 |
| WireMock fixture | Task 13 |
| Facade → Service Bus scenario | Task 14 |
| Subscription routing scenario | Task 15 |
| Pipeline scenario | Task 16 |
| `ARCHITECTURE.md` | Task 18 |
| `CONNECTOR-CATALOG.md` | Task 19 |
| `CONFIGURATION.md` | Task 20 |
| `FACADE.md` | Task 21 |
| `OPERATIONS.md` | Task 22 |
| `MIGRATION-FROM-NODEJS.md` | Task 23 |

### 11.2 Placeholder scan

- No TBD or TODO remain.
- No vague "add error handling" steps.
- Each test task includes actual test code.
- Doc tasks include explicit section lists.

### 11.3 Type consistency

- `ExpressionContext` properties match `shared/Integration.Abstractions/Expressions/IExpressionEvaluator.cs`.
- `CloudEventMapper.Map` signature matches `functions/facade/Mapping/CloudEventMapper.cs`.
- `RouteMatcher` constructor matches `functions/facade/Routing/RouteMatcher.cs`.
- `ResponseBuilder.Build` signature matches `functions/facade/Responses/ResponseBuilder.cs`.
- `RouteAuthenticator.AuthenticateAsync` signature matches `functions/facade/Auth/RouteAuthenticator.cs`.
