namespace Turnero.Web.Demo;

/// <summary>
/// Bloquea los formularios POST de Razor Pages durante la demo
/// (gestión de cuenta, cambio de contraseña, etc.), salvo el cierre de sesión.
/// Con DemoMode deshabilitado no hace nada.
/// </summary>
public sealed class DemoModePageFilter(
    DemoModeService demoMode,
    ILogger<DemoModePageFilter> logger) : IAsyncPageFilter
{
    private static readonly HashSet<string> AllowedPages = new(StringComparer.OrdinalIgnoreCase)
    {
        "/Identity/Account/Logout"
    };

    public Task OnPageHandlerSelectionAsync(PageHandlerSelectedContext context) => Task.CompletedTask;

    public async Task OnPageHandlerExecutionAsync(PageHandlerExecutingContext context, PageHandlerExecutionDelegate next)
    {
        if (!demoMode.IsEnabled)
        {
            await next();
            return;
        }

        var method = context.HttpContext.Request.Method;
        if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method))
        {
            await next();
            return;
        }

        var pagePath = context.ActionDescriptor.ViewEnginePath;
        if (!string.IsNullOrEmpty(pagePath) && AllowedPages.Contains(pagePath))
        {
            await next();
            return;
        }

        logger.LogWarning("DemoMode bloqueó {Method} en la página {Page}.", method, pagePath);

        context.Result = new ObjectResult(new { error = "Esta acción no está disponible en el modo demostración." })
        {
            StatusCode = StatusCodes.Status403Forbidden
        };
    }
}
