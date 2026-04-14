using Microsoft.Extensions.Configuration;
using OidcIdp.Infrastructure.Services;

namespace OidcIdp.UnitTests;

/// <summary>
/// Unit tests for EmailService.
/// Requirements: 14.2
/// </summary>
public class EmailServiceTests
{
    private static IConfiguration BuildConfig(Dictionary<string, string?> values)
        => new ConfigurationBuilder()
            .AddInMemoryCollection(values)
            .Build();

    private static Dictionary<string, string?> ValidSmtpConfig() => new()
    {
        ["Smtp:Host"] = "smtp.example.com",
        ["Smtp:Port"] = "587",
        ["Smtp:Username"] = "user",
        ["Smtp:Password"] = "pass",
        ["Smtp:FromAddress"] = "noreply@example.com",
        ["Smtp:EnableSsl"] = "true"
    };

    // -------------------------------------------------------------------------
    // Constructor / instantiation
    // -------------------------------------------------------------------------

    [Fact]
    public void EmailService_CanBeInstantiated_WithValidConfig()
    {
        // Arrange
        var config = BuildConfig(ValidSmtpConfig());

        // Act & Assert — constructor should not throw
        var service = new EmailService(config);
        Assert.NotNull(service);
    }

    // -------------------------------------------------------------------------
    // Missing SMTP configuration → InvalidOperationException on send
    // -------------------------------------------------------------------------

    [Fact]
    public async Task SendEmailAsync_MissingSmtpHost_ThrowsInvalidOperationException()
    {
        // Arrange — omit "Smtp:Host"
        var values = ValidSmtpConfig();
        values.Remove("Smtp:Host");
        var config = BuildConfig(values);
        var service = new EmailService(config);

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.SendEmailAsync("to@example.com", "Subject", "<p>Body</p>"));
    }

    [Fact]
    public async Task SendEmailAsync_MissingFromAddress_ThrowsInvalidOperationException()
    {
        // Arrange — omit "Smtp:FromAddress"
        var values = ValidSmtpConfig();
        values.Remove("Smtp:FromAddress");
        var config = BuildConfig(values);
        var service = new EmailService(config);

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.SendEmailAsync("to@example.com", "Subject", "<p>Body</p>"));
    }
}
