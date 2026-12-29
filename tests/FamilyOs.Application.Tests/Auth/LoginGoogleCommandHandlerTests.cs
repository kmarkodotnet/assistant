using System.Text.Json;
using FamilyOs.Application.Abstractions.Auth;
using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Auth.Commands;
using FamilyOs.Application.Auth.Options;
using FamilyOs.Application.Common.Abstractions;
using FamilyOs.Application.Common.Errors;
using FamilyOs.Application.Common.Options;
using FamilyOs.Domain.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace FamilyOs.Application.Tests.Auth;

public sealed class LoginGoogleCommandHandlerTests
{
    private readonly IGoogleTokenValidator _tokenValidator = Substitute.For<IGoogleTokenValidator>();
    private readonly IAllowlistService _allowlistService = Substitute.For<IAllowlistService>();
    private readonly IAuditLogger _auditLogger = Substitute.For<IAuditLogger>();
    private readonly IFailedLoginThrottle _failedLoginThrottle = Substitute.For<IFailedLoginThrottle>();
    private readonly IHttpContextAccessor _httpContextAccessor = Substitute.For<IHttpContextAccessor>();
    private readonly IOptions<AuthOptions> _options = Options.Create(new AuthOptions
    {
        BootstrapAdmin = "admin@test.com",
        GoogleClientId = "test-client-id",
    });
    private readonly IOptions<LoginThrottleOptions> _throttleOptions =
        Options.Create(new LoginThrottleOptions());

    [Fact]
    public async Task Handle_WhenEmailNotAllowed_ThrowsForbiddenException()
    {
        // Arrange
        _tokenValidator.ValidateAsync("token").Returns(new GoogleClaimsResult(
            "blocked@user.com", "sub123", "Blocked User"));
        _allowlistService.IsEmailAllowed("blocked@user.com").Returns(false);

        var db = Substitute.For<IFamilyOsDbContext>();
        var handler = new LoginGoogleCommandHandler(
            _tokenValidator, _allowlistService, db, _options, _throttleOptions,
            _auditLogger, _failedLoginThrottle, _httpContextAccessor);

        // Act
        var act = async () => await handler.Handle(new LoginGoogleCommand("token"), default);

        // Assert
        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task Handle_WhenEmailNotAllowed_DetailsJsonIsSafelySerialized_ForQuoteContainingEmail()
    {
        // Arrange — a double-quote in the email must not break the audit JSON structure
        // (code review finding: the old code string-interpolated this value unescaped).
        const string trickyEmail = "a\"b@x.hu";
        _tokenValidator.ValidateAsync("token").Returns(new GoogleClaimsResult(trickyEmail, "sub123", "Name"));
        _allowlistService.IsEmailAllowed(trickyEmail).Returns(false);

        string? capturedJson = null;
        _auditLogger.WhenForAnyArgs(x => x.LogAsync(default, default, default, default, default, default, default, default))
            .Do(ci => capturedJson = ci.ArgAt<string?>(6));

        var db = Substitute.For<IFamilyOsDbContext>();
        var handler = new LoginGoogleCommandHandler(
            _tokenValidator, _allowlistService, db, _options, _throttleOptions,
            _auditLogger, _failedLoginThrottle, _httpContextAccessor);

        // Act
        var act = async () => await handler.Handle(new LoginGoogleCommand("token"), default);
        await act.Should().ThrowAsync<ForbiddenException>();

        // Assert — valid, parseable JSON with the email round-tripping exactly
        capturedJson.Should().NotBeNull();
        using var doc = JsonDocument.Parse(capturedJson!);
        doc.RootElement.GetProperty("email").GetString().Should().Be(trickyEmail);
    }

    [Fact]
    public async Task Handle_WhenTokenValidatorThrows_PropagatesException()
    {
        // Arrange
        _tokenValidator.ValidateAsync("bad-token")
            .ThrowsAsync(new ForbiddenException("Érvénytelen azonosítási token."));

        var db = Substitute.For<IFamilyOsDbContext>();
        var handler = new LoginGoogleCommandHandler(
            _tokenValidator, _allowlistService, db, _options, _throttleOptions,
            _auditLogger, _failedLoginThrottle, _httpContextAccessor);

        // Act
        var act = async () => await handler.Handle(new LoginGoogleCommand("bad-token"), default);

        // Assert
        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task Handle_WhenLockedOut_ThrowsTooManyRequests_WithoutCheckingAllowlist()
    {
        // Arrange
        _tokenValidator.ValidateAsync("token").Returns(new GoogleClaimsResult(
            "user@test.com", "sub123", "User"));
        _failedLoginThrottle.IsLockedOut("user@test.com", Arg.Any<string>()).Returns(true);

        var db = Substitute.For<IFamilyOsDbContext>();
        var handler = new LoginGoogleCommandHandler(
            _tokenValidator, _allowlistService, db, _options, _throttleOptions,
            _auditLogger, _failedLoginThrottle, _httpContextAccessor);

        // Act
        var act = async () => await handler.Handle(new LoginGoogleCommand("token"), default);

        // Assert
        await act.Should().ThrowAsync<TooManyRequestsException>();
        _allowlistService.DidNotReceiveWithAnyArgs().IsEmailAllowed(default!);
    }

    [Fact]
    public async Task Handle_WhenEmailNotAllowed_RecordsFailureOnThrottle()
    {
        // Arrange
        _tokenValidator.ValidateAsync("token").Returns(new GoogleClaimsResult(
            "blocked@user.com", "sub123", "Blocked User"));
        _allowlistService.IsEmailAllowed("blocked@user.com").Returns(false);

        var db = Substitute.For<IFamilyOsDbContext>();
        var handler = new LoginGoogleCommandHandler(
            _tokenValidator, _allowlistService, db, _options, _throttleOptions,
            _auditLogger, _failedLoginThrottle, _httpContextAccessor);

        // Act
        var act = async () => await handler.Handle(new LoginGoogleCommand("token"), default);
        await act.Should().ThrowAsync<ForbiddenException>();

        // Assert
        _failedLoginThrottle.Received(1).RecordFailure("blocked@user.com", Arg.Any<string>());
        _failedLoginThrottle.DidNotReceiveWithAnyArgs().RecordSuccess(default!, default!);
    }
}
