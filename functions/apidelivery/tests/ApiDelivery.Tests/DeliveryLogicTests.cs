using ApiDelivery.Options;
using ApiDelivery.Orchestration;
using Shouldly;
using Xunit;

namespace ApiDelivery.Tests;

public sealed class PageCalculatorTests
{
    [Theory]
    [InlineData(0, 500, 0)]
    [InlineData(1, 500, 1)]
    [InlineData(500, 500, 1)]
    [InlineData(501, 500, 2)]
    [InlineData(1000, 500, 2)]
    [InlineData(1001, 500, 3)]
    public void PageCountRoundsUp(int records, int pageSize, int expectedPages)
    {
        PageCalculator.PageCount(records, pageSize).ShouldBe(expectedPages);
    }

    [Fact]
    public void SliceOffsetsByPage()
    {
        PageCalculator.Slice(0, 500).ShouldBe((0, 500));
        PageCalculator.Slice(3, 500).ShouldBe((1500, 500));
    }
}

public sealed class StatusClassifierTests
{
    private static readonly int[] Success = [200, 201];
    private static readonly int[] Terminal = [400, 401, 403, 404, 409, 422];

    [Theory]
    [InlineData(200, true)]
    [InlineData(201, true)]
    [InlineData(204, false)]
    public void SuccessFollowsTheConfiguredList(int status, bool expected)
    {
        StatusClassifier.IsSuccess(status, Success).ShouldBe(expected);
    }

    [Theory]
    [InlineData(400, true)]
    [InlineData(422, true)]
    [InlineData(500, false)] // retryable, not terminal
    [InlineData(429, false)]
    public void TerminalFollowsTheConfiguredList(int status, bool expected)
    {
        StatusClassifier.IsTerminal(status, Terminal).ShouldBe(expected);
    }
}

public sealed class InstanceIdFactoryTests
{
    [Fact]
    public void InstanceIdIsDeterministicAndFileScoped()
    {
        InstanceIdFactory.Create("partner-a", "gl", "f.json")
            .ShouldBe(InstanceIdFactory.Create("partner-a", "gl", "f.json"));
        InstanceIdFactory.Create("partner-a", "gl", "f.json")
            .ShouldNotBe(InstanceIdFactory.Create("partner-a", "gl", "g.json"));
    }
}

public sealed class ApiDeliveryOptionsValidatorTests
{
    private readonly ApiDeliveryOptionsValidator _validator = new();

    [Fact]
    public void DefaultsAreValid()
    {
        _validator.Validate(new ApiDeliveryOptions { Endpoint = "https://erp.example.com" })
            .IsValid.ShouldBeTrue();
    }

    [Fact]
    public void AadAuthRequiresTokenScope()
    {
        var result = _validator.Validate(new ApiDeliveryOptions
        {
            Endpoint = "https://erp.example.com",
            Auth = new Integration.Connectors.Http.Auth.OutboundAuthOptions
            {
                Mode = Integration.Connectors.Http.Auth.OutboundAuthMode.AadClientCredentials,
            },
        });

        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldContain(e => e.PropertyName == "Auth.TokenScope");
    }

    [Fact]
    public void RetryPolicyMustBePositive()
    {
        var result = _validator.Validate(new ApiDeliveryOptions
        {
            Endpoint = "https://erp.example.com",
            Retry = new RetryOptions { MaxAttempts = 0 },
        });

        result.IsValid.ShouldBeFalse();
    }
}
