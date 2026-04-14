using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Moq;
using OidcIdp.Api.Pages;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Domain.Models;
using OidcIdp.UnitTests.Helpers;

namespace OidcIdp.UnitTests;

/// <summary>
/// Unit tests for ForgotPasswordModel (GET + POST handlers).
/// Requirements: 14.1, 14.2, 14.4
/// </summary>
public class ForgotPasswordPageTests
{
    private static ForgotPasswordModel CreateModel(
        Mock<IPasswordResetService>? serviceMock = null,
        Mock<IUserService>? userServiceMock = null)
    {
        serviceMock ??= new Mock<IPasswordResetService>();

        // If no userServiceMock provided, create one with empty user list (email not found)
        if (userServiceMock == null)
        {
            userServiceMock = new Mock<IUserService>();
            userServiceMock.Setup(u => u.GetAllUsersAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync((IReadOnlyList<UserListItem>)new List<UserListItem>());
        }

        var model = new ForgotPasswordModel(serviceMock.Object, userServiceMock.Object);

        // Set up a minimal HttpContext so Request.Scheme / Request.Host are available
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Scheme = "https";
        httpContext.Request.Host = new HostString("idp.example.com");

        model.PageContext = new PageContext
        {
            HttpContext = httpContext
        };

        return model;
    }

    // ── GET ──────────────────────────────────────────────────────────────────

    [Fact]
    public void OnGet_ReturnsPage()
    {
        var model = CreateModel();

        var result = model.OnGet();

        Assert.IsType<PageResult>(result);
        Assert.False(model.EmailSent);
    }

    // ── POST ─────────────────────────────────────────────────────────────────

    [Fact]
    public async Task OnPost_AnyEmail_ShowsSuccessMessage()
    {
        // Email exists → shows success after sending reset email
        var serviceMock = new Mock<IPasswordResetService>();
        serviceMock
            .Setup(s => s.InitiateResetAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var userServiceMock = new Mock<IUserService>();
        userServiceMock.Setup(u => u.GetAllUsersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<UserListItem>)new List<UserListItem>
            {
                new UserListItem(Guid.NewGuid(), UnitTestData.AdminUsername, UnitTestData.AdminEmail, true, null, null, null,
                    new List<string>(), true, DateTimeOffset.UtcNow)
            });

        var model = CreateModel(serviceMock, userServiceMock);
        model.Email = UnitTestData.AdminEmail;

        var result = await model.OnPostAsync();

        Assert.IsType<PageResult>(result);
        Assert.True(model.EmailSent);
    }

    [Fact]
    public async Task OnPost_UnknownEmail_ShowsEmailError()
    {
        // Per product decision: unknown email shows error message (UX over strict OWASP)
        var serviceMock = new Mock<IPasswordResetService>();
        var model = CreateModel(serviceMock); // default mock returns empty user list
        model.Email = "nonexistent@example.com";

        var result = await model.OnPostAsync();

        Assert.IsType<PageResult>(result);
        Assert.False(model.EmailSent);
        Assert.NotNull(model.EmailError);
        // Service should NOT be called for non-existent email
        serviceMock.Verify(s => s.InitiateResetAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task OnPost_CallsInitiateResetWithCorrectBaseUrl()
    {
        var serviceMock = new Mock<IPasswordResetService>();
        string? capturedBaseUrl = null;

        serviceMock
            .Setup(s => s.InitiateResetAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<string, string, CancellationToken>((_, baseUrl, _) => capturedBaseUrl = baseUrl)
            .Returns(Task.CompletedTask);

        var userServiceMock = new Mock<IUserService>();
        userServiceMock.Setup(u => u.GetAllUsersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<UserListItem>)new List<UserListItem>
            {
                new UserListItem(Guid.NewGuid(), UnitTestData.AdminUsername, UnitTestData.AdminEmail, true, null, null, null,
                    new List<string>(), true, DateTimeOffset.UtcNow)
            });

        var model = CreateModel(serviceMock, userServiceMock);
        model.Email = UnitTestData.AdminEmail;

        await model.OnPostAsync();

        Assert.Equal("https://idp.example.com/ResetPassword", capturedBaseUrl);
    }

    [Fact]
    public async Task OnPost_CallsInitiateResetWithSubmittedEmail()
    {
        // Requirement 14.2: the submitted email is forwarded to the service
        var serviceMock = new Mock<IPasswordResetService>();
        string? capturedEmail = null;

        serviceMock
            .Setup(s => s.InitiateResetAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<string, string, CancellationToken>((email, _, _) => capturedEmail = email)
            .Returns(Task.CompletedTask);

        var userServiceMock = new Mock<IUserService>();
        userServiceMock.Setup(u => u.GetAllUsersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<UserListItem>)new List<UserListItem>
            {
                new UserListItem(Guid.NewGuid(), UnitTestData.AdminUsername, UnitTestData.AdminEmail, true, null, null, null,
                    new List<string>(), true, DateTimeOffset.UtcNow)
            });

        var model = CreateModel(serviceMock, userServiceMock);
        model.Email = UnitTestData.AdminEmail;

        await model.OnPostAsync();

        Assert.Equal(UnitTestData.AdminEmail, capturedEmail);
    }
}
