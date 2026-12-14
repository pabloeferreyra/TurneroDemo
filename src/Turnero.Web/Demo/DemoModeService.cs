namespace Turnero.Web.Demo;

/// <summary>
/// Expone el estado del modo demostración y resuelve las credenciales
/// privadas del perfil solicitado. Las credenciales no salen de este servicio
/// hacia respuestas, vistas, logs ni cookies.
/// </summary>
public sealed class DemoModeService(IOptions<DemoModeOptions> options)
{
    private readonly DemoModeOptions _options = options.Value;

    /// <summary>True solo si la configuración habilita el modo demo.</summary>
    public bool IsEnabled => _options.Enabled;

    /// <summary>True cuando la demo está habilitada y sus credenciales están completas.</summary>
    public bool IsAvailable => DemoModeValidator.IsComplete(_options);

    /// <summary>
    /// Devuelve las credenciales configuradas del perfil. Falla cerrado:
    /// si falta configuración devuelve false y no expone nada.
    /// </summary>
    public bool TryGetAccount(DemoProfile profile, out string email, out string password)
    {
        email = string.Empty;
        password = string.Empty;

        if (!_options.Enabled)
        {
            return false;
        }

        var account = _options.GetAccount(profile);
        var accountEmail = account?.Email?.Trim();
        var accountPassword = account?.Password;

        if (string.IsNullOrWhiteSpace(accountEmail) || string.IsNullOrWhiteSpace(accountPassword))
        {
            return false;
        }

        email = accountEmail;
        password = accountPassword;
        return true;
    }
}
