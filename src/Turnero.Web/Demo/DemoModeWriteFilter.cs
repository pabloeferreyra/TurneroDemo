namespace Turnero.Web.Demo;

/// <summary>
/// Bloquea en el backend las operaciones de escritura durante la demo.
/// Con DemoMode deshabilitado no hace nada: producción conserva su
/// comportamiento actual. La lista permitida es explícita (falla cerrado).
/// </summary>
public sealed class DemoModeWriteFilter(
    DemoModeService demoMode,
    ILogger<DemoModeWriteFilter> logger) : IAsyncActionFilter
{
    private static readonly HashSet<string> AllowedActions = new(StringComparer.OrdinalIgnoreCase)
    {
        // Acceso de demostración
        "POST Demo/Access",

        // Turnos: creación y edición según rol actual
        "POST Turns/Create",
        "PUT Turns/Edit",

        // Endpoints POST que solo consultan información
        "POST Turns/InitializeTurns",
        "POST Turns/CheckTurn",
        "POST Turns/ExportExcel",
        "POST Turns/ExportPdf",
        "POST Dashboard/GetDashboardData",
        "POST Patients/InitializePatients",
        "POST Allergies/InitializeAllergies",
        "POST Visits/InitializeVisits",
        "POST Vaccines/InitializeVaccines",
        "POST PermMed/Initialize",
        "POST GrowthChart/Initialize"
    };

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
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

        var controller = context.ActionDescriptor.RouteValues.TryGetValue("controller", out var controllerName)
            ? controllerName
            : null;
        var action = context.ActionDescriptor.RouteValues.TryGetValue("action", out var actionName)
            ? actionName
            : null;

        if (!string.IsNullOrEmpty(controller)
            && !string.IsNullOrEmpty(action)
            && AllowedActions.Contains($"{method.ToUpperInvariant()} {controller}/{action}"))
        {
            await next();
            return;
        }

        logger.LogWarning(
            "DemoMode bloqueó {Method} {Controller}/{Action}.",
            method,
            controller,
            action);

        context.Result = new ObjectResult(new { error = "Esta acción no está disponible en el modo demostración." })
        {
            StatusCode = StatusCodes.Status403Forbidden
        };
    }
}
