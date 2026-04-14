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
/// Unit tests for RegisterModel (GET + POST handlers).
/// Requirements: 13.1, 13.2, 13.3, 13.4, 13.5
/// </summary>
public class RegisterPageTests
{
    private static RegisterModel CreateModel(Mock<IRegistrationService>? regMock = null)
    {
        regMock ??= new Mock<IRegistrationService>();
        var model = new RegisterModel(regMock.Object);

        model.PageContext = new PageContext
        {
            HttpContext = new DefaultHttpContext()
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
    }

    // ── POST — success ────────────────────────────────────────────────────────

    [Fact]
    public async Task OnPost_ValidRequest_RedirectsToLoginWithRegisteredFlag()
    {
        // Requirement 13.4: successful registration → redirect to /Login?registered=true
        var regMock = new Mock<IRegistrationService>();
        regMock.Setup(r => r.RegisterAsync(It.IsAny<RegisterRequest>(), It.IsAny<CancellationToken>()))
               .ReturnsAsync(new RegistrationResult(Success: true, UserId: Guid.NewGuid(), Error: null, ErrorDescription: null));

        var model = CreateModel(regMock);
        model.Username = "newuser";
        model.Email = "newuser@example.com";
        model.Password = UnitTestData.ValidPassword;
        model.ConfirmPassword = UnitTestData.ValidPassword;

        var result = await model.OnPostAsync();

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/Login?registered=true", redirect.Url);
    }

    // ── POST — validation errors ──────────────────────────────────────────────

    [Fact]
    public async Task OnPost_UsernameTaken_ShowsUsernameError()
    {
        // Requirement 13.3: per-field error for username_taken
        var regMock = new Mock<IRegistrationService>();
        regMock.Setup(r => r.RegisterAsync(It.IsAny<RegisterRequest>(), It.IsAny<CancellationToken>()))
               .ReturnsAsync(new RegistrationResult(Success: false, UserId: null, Error: "username_taken", ErrorDescription: null));

        var model = CreateModel(regMock);
        model.Username = "existinguser";
        model.Email = "test@example.com";
        model.Password = UnitTestData.ValidPassword;
        model.ConfirmPassword = UnitTestData.ValidPassword;

        var result = await model.OnPostAsync();

        Assert.IsType<PageResult>(result);
        Assert.Equal("Tên đăng nhập đã được sử dụng.", model.UsernameError);
        Assert.Null(model.EmailError);
        Assert.Null(model.PasswordError);
        Assert.Null(model.ConfirmPasswordError);
    }

    [Fact]
    public async Task OnPost_EmailTaken_ShowsEmailError()
    {
        // Requirement 13.3: per-field error for email_taken
        var regMock = new Mock<IRegistrationService>();
        regMock.Setup(r => r.RegisterAsync(It.IsAny<RegisterRequest>(), It.IsAny<CancellationToken>()))
               .ReturnsAsync(new RegistrationResult(Success: false, UserId: null, Error: "email_taken", ErrorDescription: null));

        var model = CreateModel(regMock);
        model.Username = "newuser";
        model.Email = "existing@example.com";
        model.Password = UnitTestData.ValidPassword;
        model.ConfirmPassword = UnitTestData.ValidPassword;

        var result = await model.OnPostAsync();

        Assert.IsType<PageResult>(result);
        Assert.Equal("Email đã được đăng ký.", model.EmailError);
        Assert.Null(model.UsernameError);
        Assert.Null(model.PasswordError);
        Assert.Null(model.ConfirmPasswordError);
    }

    [Fact]
    public async Task OnPost_PasswordMismatch_ShowsConfirmPasswordError()
    {
        // Requirement 13.3: per-field error for password_mismatch
        var regMock = new Mock<IRegistrationService>();
        regMock.Setup(r => r.RegisterAsync(It.IsAny<RegisterRequest>(), It.IsAny<CancellationToken>()))
               .ReturnsAsync(new RegistrationResult(Success: false, UserId: null, Error: "password_mismatch", ErrorDescription: null));

        var model = CreateModel(regMock);
        model.Username = "newuser";
        model.Email = "newuser@example.com";
        model.Password = UnitTestData.ValidPassword;
        model.ConfirmPassword = "DifferentPassword!";

        var result = await model.OnPostAsync();

        Assert.IsType<PageResult>(result);
        Assert.Equal("Mật khẩu xác nhận không khớp.", model.ConfirmPasswordError);
        Assert.Null(model.UsernameError);
        Assert.Null(model.EmailError);
        Assert.Null(model.PasswordError);
    }

    [Fact]
    public async Task OnPost_PasswordTooShort_ShowsPasswordError()
    {
        // Requirement 13.2: password >= 8 chars; 13.3: per-field error for validation_error
        var errorDescription = "Mật khẩu phải có ít nhất 8 ký tự.";
        var regMock = new Mock<IRegistrationService>();
        regMock.Setup(r => r.RegisterAsync(It.IsAny<RegisterRequest>(), It.IsAny<CancellationToken>()))
               .ReturnsAsync(new RegistrationResult(Success: false, UserId: null, Error: "validation_error", ErrorDescription: errorDescription));

        var model = CreateModel(regMock);
        model.Username = "newuser";
        model.Email = "newuser@example.com";
        model.Password = "short";
        model.ConfirmPassword = "short";

        var result = await model.OnPostAsync();

        Assert.IsType<PageResult>(result);
        Assert.Equal(errorDescription, model.PasswordError);
        Assert.Null(model.UsernameError);
        Assert.Null(model.EmailError);
        Assert.Null(model.ConfirmPasswordError);
    }

    // ── POST — passes correct data to service ─────────────────────────────────

    [Fact]
    public async Task OnPost_PassesAllFieldsToRegistrationService()
    {
        // Requirement 13.1: all form fields are forwarded to the service
        var regMock = new Mock<IRegistrationService>();
        RegisterRequest? capturedRequest = null;

        regMock.Setup(r => r.RegisterAsync(It.IsAny<RegisterRequest>(), It.IsAny<CancellationToken>()))
               .Callback<RegisterRequest, CancellationToken>((req, _) => capturedRequest = req)
               .ReturnsAsync(new RegistrationResult(Success: true, UserId: Guid.NewGuid(), Error: null, ErrorDescription: null));

        var model = CreateModel(regMock);
        model.Username = UnitTestData.AdminUsername;
        model.Email = UnitTestData.AdminEmail;
        model.Password = "SecurePass1!";
        model.ConfirmPassword = "SecurePass1!";
        model.GivenName = UnitTestData.AdminGivenName;
        model.FamilyName = UnitTestData.AdminFamilyName;

        await model.OnPostAsync();

        Assert.NotNull(capturedRequest);
        Assert.Equal(UnitTestData.AdminUsername, capturedRequest!.Username);
        Assert.Equal(UnitTestData.AdminEmail, capturedRequest.Email);
        Assert.Equal("SecurePass1!", capturedRequest.Password);
        Assert.Equal("SecurePass1!", capturedRequest.ConfirmPassword);
        Assert.Equal(UnitTestData.AdminGivenName, capturedRequest.GivenName);
        Assert.Equal(UnitTestData.AdminFamilyName, capturedRequest.FamilyName);
    }
}
