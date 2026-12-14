using Turnero.Web.Demo;
using Xunit;

namespace Turnero.Test;

/// <summary>
/// Pruebas de la configuración del modo demostración.
/// </summary>
public class DemoModeConfigurationTests
{
    private static DemoModeOptions EnabledOptions() => new()
    {
        Enabled = true,
        Access = new DemoAccessOptions
        {
            Ingreso = new DemoAccountOptions { Email = "ingreso@demo.test", Password = "DemoIngreso123" },
            Medico = new DemoAccountOptions { Email = "medico@demo.test", Password = "DemoMedico123" }
        }
    };

    [Fact]
    public void DisabledModeNeedsNoCredentials()
    {
        var options = new DemoModeOptions { Enabled = false };

        Assert.Empty(DemoModeValidator.Validate(options, isProduction: true));
        Assert.False(new DemoModeService(Microsoft.Extensions.Options.Options.Create(options)).IsAvailable);
    }

    [Theory]
    [InlineData("Ingreso", "Email")]
    [InlineData("Ingreso", "Password")]
    [InlineData("Medico", "Email")]
    [InlineData("Medico", "Password")]
    public void MissingCredentialsFailValidation(string profile, string missingField)
    {
        var options = EnabledOptions();
        if (missingField == "Email")
        {
            if (profile == "Ingreso") { options.Access.Ingreso!.Email = null; }
            else { options.Access.Medico!.Email = " "; }
        }
        else if (profile == "Ingreso")
        {
            options.Access.Ingreso!.Password = null;
        }
        else
        {
            options.Access.Medico!.Password = string.Empty;
        }

        var errors = DemoModeValidator.Validate(options, isProduction: false);

        Assert.Contains(errors, error => error.Contains("es obligatorio", StringComparison.Ordinal));
        Assert.DoesNotContain(errors, error => error.Contains("DemoIngreso123", StringComparison.Ordinal));
        Assert.DoesNotContain(errors, error => error.Contains("DemoMedico123", StringComparison.Ordinal));
    }

    [Fact]
    public void ShortPasswordFailsValidation()
    {
        var options = EnabledOptions();
        options.Access.Medico!.Password = "corta";

        var errors = DemoModeValidator.Validate(options, isProduction: false);

        Assert.Contains(errors, error => error.Contains("al menos", StringComparison.Ordinal));
    }

    [Fact]
    public void SameAccountForBothProfilesFailsValidation()
    {
        var options = EnabledOptions();
        options.Access.Medico!.Email = options.Access.Ingreso!.Email;

        var errors = DemoModeValidator.Validate(options, isProduction: false);

        Assert.Contains(errors, error => error.Contains("cuentas distintas", StringComparison.Ordinal));
    }

    [Fact]
    public void ProductionRequiresExplicitConfirmation()
    {
        var options = EnabledOptions();

        var errors = DemoModeValidator.Validate(options, isProduction: true);

        Assert.Contains(errors, error => error.Contains("AllowInProduction", StringComparison.Ordinal));

        options.AllowInProduction = true;
        Assert.Empty(DemoModeValidator.Validate(options, isProduction: true));
    }

    [Fact]
    public void CompleteConfigurationEnablesService()
    {
        var service = new DemoModeService(Microsoft.Extensions.Options.Options.Create(EnabledOptions()));

        Assert.True(service.IsEnabled);
        Assert.True(service.IsAvailable);
        Assert.True(service.TryGetAccount(DemoProfile.Ingreso, out var email, out var password));
        Assert.Equal("ingreso@demo.test", email);
        Assert.Equal("DemoIngreso123", password);
    }

    [Fact]
    public void ServiceFailsClosedWhenCredentialsAreMissing()
    {
        var service = new DemoModeService(
            Microsoft.Extensions.Options.Options.Create(new DemoModeOptions { Enabled = true }));

        Assert.True(service.IsEnabled);
        Assert.False(service.IsAvailable);
        Assert.False(service.TryGetAccount(DemoProfile.Medico, out var email, out var password));
        Assert.Empty(email);
        Assert.Empty(password);
    }

    [Fact]
    public void DisabledServiceNeverReturnsCredentials()
    {
        var service = new DemoModeService(
            Microsoft.Extensions.Options.Options.Create(new DemoModeOptions { Enabled = false }));

        Assert.False(service.TryGetAccount(DemoProfile.Ingreso, out _, out _));
    }

    [Fact]
    public void ProfilesMapToDedicatedIdentityRoles()
    {
        Assert.Equal(RolesConstants.Ingreso, DemoProfileRoles.Expected(DemoProfile.Ingreso));
        Assert.Equal(RolesConstants.Medico, DemoProfileRoles.Expected(DemoProfile.Medico));
    }
}
