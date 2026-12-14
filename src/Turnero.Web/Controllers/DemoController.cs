namespace Turnero.Web.Controllers;

/// <summary>
/// Acceso público de demostración. Reutiliza el flujo de autenticación
/// existente (Firebase + ASP.NET Identity) y crea la cookie con
/// IdentityConstants.ApplicationScheme. No acepta del cliente credenciales,
/// UIDs ni roles: solo el nombre de uno de los dos perfiles habilitados.
/// </summary>
[AllowAnonymous]
[Route("demo")]
public sealed class DemoController(
    IFirebaseAuthService firebaseAuthService,
    UserManager<IdentityUser> userManager,
    DemoModeService demoMode,
    ILogger<DemoController> logger) : Controller
{
    private static readonly string[] SignInClaims =
    [
        "role"
    ];

    [HttpGet("")]
    public IActionResult Index()
    {
        Response.Headers.CacheControl = "no-store";
        return View(new DemoIndexViewModel { IsAvailable = demoMode.IsAvailable });
    }

    [HttpPost("access")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("DemoAccess")]
    public async Task<IActionResult> Access([FromForm] string? profile)
    {
        Response.Headers.CacheControl = "no-store";

        // 1. La demo debe estar habilitada.
        if (!demoMode.IsEnabled)
        {
            return NotFound();
        }

        // 2. El perfil solicitado se limita a los dos perfiles habilitados.
        if (!TryParseProfile(profile, out var selectedProfile))
        {
            return BadRequest(new { error = "Perfil de demostración inválido." });
        }

        // 3. Credenciales privadas del servidor para el perfil solicitado.
        if (!demoMode.TryGetAccount(selectedProfile, out var email, out var password))
        {
            logger.LogError("DemoMode no tiene credenciales completas para el perfil {Profile}.", selectedProfile);
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        // 4. Firebase valida las credenciales con el flujo existente.
        FirebaseSessionDto session;
        try
        {
            session = await firebaseAuthService.LoginAsync(new UserLoginRequestDTO
            {
                Email = email,
                Password = password
            });
        }
        catch (Exception exception)
        {
            logger.LogWarning("DemoMode: Firebase rechazó el ingreso del perfil {Profile} ({Error}).",
                selectedProfile, exception.GetType().Name);
            return StatusCode(StatusCodes.Status403Forbidden);
        }

        // 5. Firebase debe devolver LocalId e IdToken.
        if (session is null
            || string.IsNullOrWhiteSpace(session.LocalId)
            || string.IsNullOrWhiteSpace(session.IdToken))
        {
            logger.LogWarning("DemoMode: Firebase no devolvió LocalId/IdToken para el perfil {Profile}.", selectedProfile);
            return StatusCode(StatusCodes.Status403Forbidden);
        }

        // 6. El usuario debe existir en ASP.NET Identity (no se crea nada).
        var user = await userManager.FindByIdAsync(session.LocalId);
        if (user is null)
        {
            logger.LogWarning("DemoMode: el perfil {Profile} no tiene usuario de Identity.", selectedProfile);
            return StatusCode(StatusCodes.Status403Forbidden);
        }

        // 7. El usuario debe tener exactamente el rol esperado.
        var expectedRole = DemoProfileRoles.Expected(selectedProfile);
        var roles = await userManager.GetRolesAsync(user);
        if (roles.Count != 1 || !string.Equals(roles[0], expectedRole, StringComparison.OrdinalIgnoreCase))
        {
            logger.LogWarning("DemoMode: los roles del perfil {Profile} no coinciden con el rol esperado.", selectedProfile);
            return StatusCode(StatusCodes.Status403Forbidden);
        }

        // 8. Los claims de Firebase no pueden contradecir el rol esperado.
        if (session.Claims.TryGetValue(SignInClaims[0], out var roleClaim) && roleClaim is not null)
        {
            var firebaseRole = roleClaim.ToString();
            if (!string.IsNullOrWhiteSpace(firebaseRole)
                && !string.Equals(firebaseRole, expectedRole, StringComparison.OrdinalIgnoreCase))
            {
                logger.LogWarning("DemoMode: el claim de rol de Firebase contradice el rol esperado del perfil {Profile}.", selectedProfile);
                return StatusCode(StatusCodes.Status403Forbidden);
            }
        }

        // 9. Mismos claims y esquema que el login tradicional.
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id),
            new(ClaimTypes.Name, user.UserName ?? user.Email ?? user.Id),
            new(ClaimTypes.Email, user.Email ?? string.Empty),
            new(ClaimTypes.Role, expectedRole)
        };

        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            claims,
            IdentityConstants.ApplicationScheme,
            ClaimTypes.Name,
            ClaimTypes.Role));

        // 10. Cookie de autenticación de Identity.
        await HttpContext.SignInAsync(IdentityConstants.ApplicationScheme, principal,
            new AuthenticationProperties
            {
                IsPersistent = false,
                ExpiresUtc = DateTimeOffset.UtcNow.AddHours(4)
            });

        logger.LogInformation("DemoMode: ingreso habilitado para el perfil {Profile}.", selectedProfile);
        return LocalRedirect("/Turns");
    }

    private static bool TryParseProfile(string? value, out DemoProfile profile)
    {
        profile = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var candidate = value.Trim();
        if (string.Equals(candidate, nameof(DemoProfile.Ingreso), StringComparison.OrdinalIgnoreCase))
        {
            profile = DemoProfile.Ingreso;
            return true;
        }

        if (string.Equals(candidate, nameof(DemoProfile.Medico), StringComparison.OrdinalIgnoreCase))
        {
            profile = DemoProfile.Medico;
            return true;
        }

        return false;
    }
}
