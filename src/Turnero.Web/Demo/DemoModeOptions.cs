namespace Turnero.Web.Demo;

/// <summary>Perfiles de demostración habilitados.</summary>
public enum DemoProfile
{
    Ingreso,
    Medico
}

/// <summary>Credenciales privadas de una cuenta de demostración.</summary>
public sealed class DemoAccountOptions
{
    public string? Email { get; set; }

    public string? Password { get; set; }
}

/// <summary>Cuentas de demostración por perfil.</summary>
public sealed class DemoAccessOptions
{
    public DemoAccountOptions? Ingreso { get; set; }

    public DemoAccountOptions? Medico { get; set; }
}

/// <summary>
/// Sección "DemoMode" de la configuración. Deshabilitada por defecto.
/// Las contraseñas viven solo en la configuración privada del servidor.
/// </summary>
public sealed class DemoModeOptions
{
    public const string SectionName = "DemoMode";

    public bool Enabled { get; set; }

    /// <summary>
    /// Confirmación explícita para habilitar la demo en Production.
    /// Evita habilitarla por error en la instancia productiva.
    /// </summary>
    public bool AllowInProduction { get; set; }

    public DemoAccessOptions Access { get; set; } = new();

    public DemoAccountOptions? GetAccount(DemoProfile profile) => profile switch
    {
        DemoProfile.Ingreso => Access.Ingreso,
        DemoProfile.Medico => Access.Medico,
        _ => null
    };
}

/// <summary>Mapeo perfil demo -> rol de ASP.NET Identity.</summary>
public static class DemoProfileRoles
{
    public static string Expected(DemoProfile profile) => profile switch
    {
        DemoProfile.Ingreso => RolesConstants.Ingreso,
        DemoProfile.Medico => RolesConstants.Medico,
        _ => throw new ArgumentOutOfRangeException(nameof(profile))
    };
}
