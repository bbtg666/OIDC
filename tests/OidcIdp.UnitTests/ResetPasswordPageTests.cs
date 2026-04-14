using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Moq;
using OidcIdp.Api.Pages;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Domain.Models;

namespace OidcIdp.UnitTests;

/// <summary>
/// Unit tests for ResetPasswordModel (GET + POST handlers).
/// Requirements: 14.5, 14.6, 14.7
/// </summary>
public class ResetPasswordPageTests
{
    private static ResetPasswordModel CreateModel(Mock<IPasswordResetService>? serviceMock = null)
    {
        serviceMock ??= new Mock<IPasswordResetService>();

        var model = new ResetPasswordModel(serviceMock.Object);

        model.PageContext = new PageContext
        {
            HttpContext = new DefaultHttpContext()
        };

        return model;
    }

    // ── GET ──────────────────────────────────────────────────────────────────

    [Fact]
    public async Task OnGet_ValidToken_ShowsForm()
    {
        // Requirement 14.5: valid token → show the reset form (TokenInvalid = false)
        var serviceMock = new Mock<IPasswordResetService>();
        serviceMock
            .Setup(s => s.ValidateTokenAsync("valid-token", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Guid.NewGuid());

        var model = CreateModel(serviceMock);
        model.Token = "valid-token";

        var result = await model.OnGetAsync();

        Assert.IsType<PageResult>(result);
        Assert.False(model.TokenInvalid);
    }

    [Fact]
    public async Task OnGet_InvalidToken_ShowsError()
    {
        // Requirement 14.7: invalid/expired token → TokenInvalid = true
        var serviceMock = new Mock<IPasswordResetService>();
        serviceMock
            .Setup(s => s.ValidateTokenAsync("bad-token", It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid?)null);

        var model = CreateModel(serviceMock);
        model.Token = "bad-token";

        var result = await model.OnGetAsync();

        Assert.IsType<PageResult>(result);
        Assert.True(model.TokenInvalid);
    }

    [Fact]
    public async Task OnGet_EmptyToken_ShowsError()
    {
        // Requirement 14.7: empty token → treat as invalid without calling service
        var serviceMock = new Mock<IPasswordResetService>();

        var model = CreateModel(serviceMock);
        model.Token = string.Empty;

        var result = await model.OnGetAsync();

        Assert.IsType<PageResult>(result);
        Assert.True(model.TokenInvalid);

        // Service should NOT be called for an empty token
        serviceMock.Verify(
            s => s.ValidateTokenAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    // ── POST ─────────────────────────────────────────────────────────────────

    [Fact]
    public async Task OnPost_ValidReset_RedirectsToLoginWithResetFlag()
    {
        // Requirement 14.6: successful reset → redirect to /Login?reset=true
        var serviceMock = new Mock<IPasswordResetService>();
        serviceMock
            .Setup(s => s.ResetPasswordAsync("valid-token", "NewPassword1!", "NewPassword1!", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResetPasswordResult(Success: true, Error: null, ErrorDescription: null));

        var model = CreateModel(serviceMock);
        model.Token = "valid-token";
        model.NewPassword = "NewPassword1!";
        model.ConfirmPassword = "NewPassword1!";

        var result = await model.OnPostAsync();

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/Login?reset=true", redirect.Url);
    }

    [Fact]
    public async Task OnPost_InvalidToken_ShowsGeneralError()
    {
        // Error mapping: "invalid_token" → GeneralError
        var serviceMock = new Mock<IPasswordResetService>();
        serviceMock
            .Setup(s => s.ResetPasswordAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResetPasswordResult(Success: false, Error: "invalid_token", ErrorDescription: null));

        var model = CreateModel(serviceMock);
        model.Token = "expired-token";
        model.NewPassword = "NewPassword1!";
        model.ConfirmPassword = "NewPassword1!";

        var result = await model.OnPostAsync();

        Assert.IsType<PageResult>(result);
        Assert.Equal("Link đặt lại mật khẩu không hợp lệ hoặc đã hết hạn.", model.GeneralError);
        Assert.Null(model.NewPasswordError);
        Assert.Null(model.ConfirmPasswordError);
    }

    [Fact]
    public async Task OnPost_PasswordMismatch_ShowsConfirmPasswordError()
    {
        // Error mapping: "password_mismatch" → ConfirmPasswordError
        var serviceMock = new Mock<IPasswordResetService>();
        serviceMock
            .Setup(s => s.ResetPasswordAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResetPasswordResult(Success: false, Error: "password_mismatch", ErrorDescription: null));

        var model = CreateModel(serviceMock);
        model.Token = "valid-token";
        model.NewPassword = "NewPassword1!";
        model.ConfirmPassword = "DifferentPassword!";

        var result = await model.OnPostAsync();

        Assert.IsType<PageResult>(result);
        Assert.Equal("Mật khẩu xác nhận không khớp.", model.ConfirmPasswordError);
        Assert.Null(model.NewPasswordError);
        Assert.Null(model.GeneralError);
    }

    [Fact]
    public async Task OnPost_PasswordTooShort_ShowsNewPasswordError()
    {
        // Error mapping: "validation_error" → NewPasswordError = result.ErrorDescription
        var errorDescription = "Mật khẩu phải có ít nhất 8 ký tự.";
        var serviceMock = new Mock<IPasswordResetService>();
        serviceMock
            .Setup(s => s.ResetPasswordAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResetPasswordResult(Success: false, Error: "validation_error", ErrorDescription: errorDescription));

        var model = CreateModel(serviceMock);
        model.Token = "valid-token";
        model.NewPassword = "short";
        model.ConfirmPassword = "short";

        var result = await model.OnPostAsync();

        Assert.IsType<PageResult>(result);
        Assert.Equal(errorDescription, model.NewPasswordError);
        Assert.Null(model.ConfirmPasswordError);
        Assert.Null(model.GeneralError);
    }
}
