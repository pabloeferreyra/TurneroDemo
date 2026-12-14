using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turnero.Web.Demo;
using Xunit;

namespace Turnero.Test;

/// <summary>
/// Pruebas de las restricciones de escritura en modo demostración.
/// Los endpoints se invocan directamente a través del filtro para demostrar
/// que el bloqueo ocurre en el backend y no solo en la interfaz.
/// </summary>
public class DemoModeWriteFilterTests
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

    private static (DemoModeWriteFilter Filter, ActionExecutingContext Context) CreateFilter(
        DemoModeOptions options,
        string method,
        string controller,
        string action)
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Method = method;

        var descriptor = new ControllerActionDescriptor
        {
            ControllerName = controller,
            ActionName = action
        };
        descriptor.RouteValues["controller"] = controller;
        descriptor.RouteValues["action"] = action;

        var context = new ActionExecutingContext(
            new ActionContext(httpContext, new RouteData(), descriptor),
            new List<IFilterMetadata>(),
            new Dictionary<string, object?>(),
            new object());

        var filter = new DemoModeWriteFilter(
            new DemoModeService(Options.Create(options)),
            Mock.Of<ILogger<DemoModeWriteFilter>>());

        return (filter, context);
    }

    private static async Task<(bool NextCalled, ActionExecutingContext Context)> RunAsync(
        DemoModeOptions options,
        string method,
        string controller,
        string action)
    {
        var (filter, context) = CreateFilter(options, method, controller, action);
        var nextCalled = false;

        await filter.OnActionExecutionAsync(context, () =>
        {
            nextCalled = true;
            return Task.FromResult<ActionExecutedContext>(null!);
        });

        return (nextCalled, context);
    }

    [Fact]
    public async Task DisabledDemoDoesNotBlockAnyWrite()
    {
        var (nextCalled, context) = await RunAsync(
            new DemoModeOptions { Enabled = false }, "POST", "Patients", "Create");

        Assert.True(nextCalled);
        Assert.Null(context.Result);
    }

    [Theory]
    [InlineData("POST", "Patients", "Create")]
    [InlineData("PUT", "Patients", "Edit")]
    [InlineData("DELETE", "Patients", "Delete")]
    [InlineData("PUT", "PersonalBackground", "Edit")]
    [InlineData("PUT", "PerinatalBackground", "Edit")]
    [InlineData("PUT", "CongError", "Edit")]
    [InlineData("PUT", "ParentsData", "Edit")]
    [InlineData("DELETE", "ParentsData", "Delete")]
    [InlineData("POST", "Visits", "Create")]
    [InlineData("POST", "Allergies", "Create")]
    [InlineData("POST", "Allergies", "Edit")]
    [InlineData("DELETE", "Allergies", "Delete")]
    [InlineData("POST", "Vaccines", "Create")]
    [InlineData("POST", "Vaccines", "Edit")]
    [InlineData("DELETE", "Vaccines", "Delete")]
    [InlineData("POST", "PermMed", "Create")]
    [InlineData("DELETE", "PermMed", "Delete")]
    [InlineData("POST", "GrowthChart", "Create")]
    [InlineData("POST", "GrowthChart", "Edit")]
    [InlineData("DELETE", "GrowthChart", "Delete")]
    [InlineData("DELETE", "Turns", "Delete")]
    [InlineData("POST", "Turns", "Accessed")]
    [InlineData("POST", "Turns", "Availability")]
    [InlineData("POST", "Administration", "DeleteUser")]
    [InlineData("POST", "Administration", "CreateRole")]
    [InlineData("POST", "Administration", "EditUsersInRole")]
    [InlineData("POST", "Medics", "Create")]
    [InlineData("POST", "Medics", "Delete")]
    [InlineData("POST", "TimeTurn", "Create")]
    [InlineData("POST", "TimeTurn", "Delete")]
    [InlineData("POST", "MercadoPagoSubscriptions", "Create")]
    [InlineData("POST", "Firebase", "Register")]
    [InlineData("POST", "Public", "Create")]
    public async Task EnabledDemoBlocksForbiddenWrites(string method, string controller, string action)
    {
        var (nextCalled, context) = await RunAsync(EnabledOptions(), method, controller, action);

        Assert.False(nextCalled);
        var result = Assert.IsType<ObjectResult>(context.Result);
        Assert.Equal(StatusCodes.Status403Forbidden, result.StatusCode);
    }

    [Theory]
    [InlineData("POST", "Turns", "Create")]
    [InlineData("PUT", "Turns", "Edit")]
    [InlineData("POST", "Turns", "InitializeTurns")]
    [InlineData("POST", "Turns", "CheckTurn")]
    [InlineData("POST", "Turns", "ExportExcel")]
    [InlineData("POST", "Turns", "ExportPdf")]
    [InlineData("POST", "Dashboard", "GetDashboardData")]
    [InlineData("POST", "Patients", "InitializePatients")]
    [InlineData("POST", "Allergies", "InitializeAllergies")]
    [InlineData("POST", "Visits", "InitializeVisits")]
    [InlineData("POST", "Vaccines", "InitializeVaccines")]
    [InlineData("POST", "PermMed", "Initialize")]
    [InlineData("POST", "GrowthChart", "Initialize")]
    [InlineData("POST", "Demo", "Access")]
    public async Task EnabledDemoAllowsTurnsAndReadOnlyPosts(string method, string controller, string action)
    {
        var (nextCalled, context) = await RunAsync(EnabledOptions(), method, controller, action);

        Assert.True(nextCalled);
        Assert.Null(context.Result);
    }

    [Theory]
    [InlineData("GET", "Patients", "Create")]
    [InlineData("GET", "Patients", "Details")]
    [InlineData("GET", "Turns", "Index")]
    [InlineData("GET", "Patients", "Pdf")]
    public async Task EnabledDemoAllowsReadRequests(string method, string controller, string action)
    {
        var (nextCalled, context) = await RunAsync(EnabledOptions(), method, controller, action);

        Assert.True(nextCalled);
        Assert.Null(context.Result);
    }

    [Fact]
    public async Task EnabledDemoWithIncompleteConfigurationStillBlocksWrites()
    {
        var (nextCalled, context) = await RunAsync(
            new DemoModeOptions { Enabled = true, Access = new DemoAccessOptions() },
            "POST", "Patients", "Create");

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ObjectResult>(context.Result).StatusCode);
    }
}
