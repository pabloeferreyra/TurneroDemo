using System.ComponentModel.DataAnnotations;

namespace Turnero.Web.Demo;

/// <summary>
/// Valida la configuración de la demo cuando está habilitada.
/// Los mensajes nunca incluyen contraseñas ni correos completos.
/// </summary>
public static class DemoModeValidator
{
    public const int MinimumPasswordLength = 8;

    public static IReadOnlyList<string> Validate(DemoModeOptions? options, bool isProduction)
    {
        var errors = new List<string>();
        if (options is null)
        {
            return ["DemoMode configuration is missing."];
        }

        if (!options.Enabled)
        {
            return errors;
        }

        if (isProduction && !options.AllowInProduction)
        {
            errors.Add("DemoMode:Enabled no se permite con entorno Production salvo que DemoMode:AllowInProduction sea true. La demo debe correr en una instancia aislada.");
        }

        ValidateAccount(options.Access?.Ingreso, nameof(DemoProfile.Ingreso), errors);
        ValidateAccount(options.Access?.Medico, nameof(DemoProfile.Medico), errors);

        var ingresoEmail = options.Access?.Ingreso?.Email?.Trim();
        var medicoEmail = options.Access?.Medico?.Email?.Trim();
        if (!string.IsNullOrWhiteSpace(ingresoEmail)
            && !string.IsNullOrWhiteSpace(medicoEmail)
            && string.Equals(ingresoEmail, medicoEmail, StringComparison.OrdinalIgnoreCase))
        {
            errors.Add("DemoMode:Access:Ingreso:Email y DemoMode:Access:Medico:Email deben ser cuentas distintas.");
        }

        return errors;
    }

    /// <summary>True cuando la demo está habilitada y sus credenciales están completas.</summary>
    public static bool IsComplete(DemoModeOptions? options) =>
        options is not null
        && options.Enabled
        && Validate(options, isProduction: false).Count == 0;

    private static void ValidateAccount(DemoAccountOptions? account, string profileName, List<string> errors)
    {
        var email = account?.Email?.Trim();
        var password = account?.Password;

        if (string.IsNullOrWhiteSpace(email))
        {
            errors.Add($"DemoMode:Access:{profileName}:Email es obligatorio cuando DemoMode:Enabled es true.");
        }
        else if (!new EmailAddressAttribute().IsValid(email))
        {
            errors.Add($"DemoMode:Access:{profileName}:Email no es un correo válido.");
        }

        if (string.IsNullOrWhiteSpace(password))
        {
            errors.Add($"DemoMode:Access:{profileName}:Password es obligatorio cuando DemoMode:Enabled es true.");
        }
        else if (password.Length < MinimumPasswordLength)
        {
            errors.Add($"DemoMode:Access:{profileName}:Password debe tener al menos {MinimumPasswordLength} caracteres.");
        }
    }
}
