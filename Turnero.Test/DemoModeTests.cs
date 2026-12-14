using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turnero.Web.Controllers;
using Turnero.Web.Demo;
using Xunit;

namespace Turnero.Test;

/// <summary>
/// Pruebas del acceso automático de demostración: configuración,
/// selección de perfil y validaciones cerradas del backend.
/// </summary>
public class DemoModeTests
{
    private const string IngresoEmail = "demo.ingreso@turnero.demo";
    private const string IngresoPassword = "DemoIngreso123";
    private const string MedicoEmail = "demo.medico@turnero.demo";
    private const string MedicoPassword = "DemoMedico123";

    private sealed record Harness(
        DemoController Controller,
        Mock<IFirebaseAuthService> Firebase,
        Mock<UserManager<IdentityUser>> Users,
        List<ClaimsPrincipal> SignIns);

    private static DemoModeOptions EnabledOptions() => new()
    {
        Enabled = true,
        Access = new DemoAccessOptions
        {
            Ingreso = new DemoAccountOptions { Email = IngresoEmail, Password = IngresoPassword },
            Medico = new DemoAccountOptions { Email = MedicoEmail, Password = MedicoPassword }
        }
    };

    private static Harness CreateHarness(DemoModeOptions options)
    {
        var firebase = new Mock<IFirebaseAuthService>();
        var users = new Mock<UserManager<IdentityUser>>(
            Mock.Of<IUserStore<IdentityUser>>(), null!, null!, null!, null!, null!, null!, null!, null!);
        var service = new DemoModeService(Options.Create(options));
        var controller = new DemoController(
            firebase.Object, users.Object, service, Mock.Of<ILogger<DemoController>>());

        var signIns = new List<ClaimsPrincipal>();
        var authentication = new Mock<IAuthenticationService>();
        authentication
            .Setup(auth => auth.SignInAsync(
                It.IsAny<HttpContext>(),
                It.IsAny<string>(),
                It.IsAny<ClaimsPrincipal>(),
                It.IsAny<AuthenticationProperties>()))
            .Callback<HttpContext, string, ClaimsPrincipal, AuthenticationProperties>(
                (_, _, principal, _) => signIns.Add(principal))
            .Returns(Task.CompletedTask);

        var services = new ServiceCollection();
        services.AddSingleton(authentication.Object);
        services.AddSingleton(Mock.Of<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataDictionaryFactory>());

        var httpContext = new DefaultHttpContext
        {
            RequestServices = services.BuildServiceProvider()
        };
        httpContext.Request.Method = HttpMethods.Post;

        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };

        return new Harness(controller, firebase, users, signIns);
    }

    private static void SetupSession(
        Harness harness,
        string localId,
        string? firebaseRole = null,
        bool includeRoleClaim = true)
    {
        var claims = new Dictionary<string, object?>();
        if (includeRoleClaim)
        {
            claims["role"] = firebaseRole;
        }

        harness.Firebase
            .Setup(service => service.LoginAsync(It.IsAny<UserLoginRequestDTO>()))
            .ReturnsAsync(new FirebaseSessionDto
            {
                LocalId = localId,
                IdToken = "id-token",
                Claims = claims
            });
    }

    private static void SetupUser(Harness harness, string localId, params string[] roles)
    {
        var user = new IdentityUser
        {
            Id = localId,
            UserName = "Demo",
            Email = "demo@turnero.demo"
        };

        harness.Users.Setup(manager => manager.FindByIdAsync(localId)).ReturnsAsync(user);
        harness.Users.Setup(manager => manager.GetRolesAsync(user)).ReturnsAsync(roles);
    }

    #region DemoMode deshabilitado

    [Fact]
    public async Task DisabledDemoRejectsAccessAndDoesNotCallFirebase()
    {
        var harness = CreateHarness(new DemoModeOptions { Enabled = false });

        var result = await harness.Controller.Access("Ingreso");

        Assert.IsType<NotFoundResult>(result);
        harness.Firebase.Verify(
            service => service.LoginAsync(It.IsAny<UserLoginRequestDTO>()), Times.Never);
        Assert.Empty(harness.SignIns);
    }

    [Fact]
    public void DisabledDemoWelcomePageReportsUnavailable()
    {
        var harness = CreateHarness(new DemoModeOptions { Enabled = false });

        var view = Assert.IsType<ViewResult>(harness.Controller.Index());
        var model = Assert.IsType<Turnero.Web.Models.DemoIndexViewModel>(view.Model);

        Assert.False(model.IsAvailable);
    }

    #endregion

    #region Perfil solicitado

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Admin")]
    [InlineData("1")]
    [InlineData("uid-123")]
    public async Task InvalidProfileIsRejectedWithoutCallingFirebase(string? profile)
    {
        var harness = CreateHarness(EnabledOptions());

        var result = await harness.Controller.Access(profile);

        Assert.IsType<BadRequestObjectResult>(result);
        harness.Firebase.Verify(
            service => service.LoginAsync(It.IsAny<UserLoginRequestDTO>()), Times.Never);
        Assert.Empty(harness.SignIns);
    }

    #endregion

    #region Configuración

    [Fact]
    public async Task MissingCredentialsFailClosedWithoutCallingFirebase()
    {
        var harness = CreateHarness(new DemoModeOptions { Enabled = true, Access = new DemoAccessOptions() });

        var result = await harness.Controller.Access("Medico");

        var statusCode = Assert.IsType<StatusCodeResult>(result);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, statusCode.StatusCode);
        harness.Firebase.Verify(
            service => service.LoginAsync(It.IsAny<UserLoginRequestDTO>()), Times.Never);
    }

    [Fact]
    public async Task ProfileUsesOnlyItsConfiguredCredentials()
    {
        var harness = CreateHarness(EnabledOptions());
        SetupSession(harness, "uid-ingreso", RolesConstants.Ingreso);
        SetupUser(harness, "uid-ingreso", RolesConstants.Ingreso);

        await harness.Controller.Access("Ingreso");

        harness.Firebase.Verify(service => service.LoginAsync(
            It.Is<UserLoginRequestDTO>(request =>
                request.Email == IngresoEmail && request.Password == IngresoPassword)), Times.Once);
    }

    #endregion

    #region Ingreso habilitado

    [Fact]
    public async Task IngresoAccessSignsInWithIdentitySchemeAndRedirectsToTurns()
    {
        var harness = CreateHarness(EnabledOptions());
        SetupSession(harness, "uid-ingreso", RolesConstants.Ingreso);
        SetupUser(harness, "uid-ingreso", RolesConstants.Ingreso);

        var result = await harness.Controller.Access("Ingreso");

        var redirect = Assert.IsType<LocalRedirectResult>(result);
        Assert.Equal("/Turns", redirect.Url);

        var principal = Assert.Single(harness.SignIns);
        Assert.Equal(IdentityConstants.ApplicationScheme, principal.Identity!.AuthenticationType);
        Assert.True(principal.IsInRole(RolesConstants.Ingreso));
        Assert.False(principal.IsInRole(RolesConstants.Medico));
        Assert.Equal("uid-ingreso", principal.FindFirst(ClaimTypes.NameIdentifier)!.Value);
    }

    [Fact]
    public async Task MedicoAccessSignsInWithMedicoRole()
    {
        var harness = CreateHarness(EnabledOptions());
        SetupSession(harness, "uid-medico", RolesConstants.Medico);
        SetupUser(harness, "uid-medico", RolesConstants.Medico);

        var result = await harness.Controller.Access("Medico");

        Assert.IsType<LocalRedirectResult>(result);
        var principal = Assert.Single(harness.SignIns);
        Assert.True(principal.IsInRole(RolesConstants.Medico));
        Assert.False(principal.IsInRole(RolesConstants.Ingreso));
        harness.Firebase.Verify(service => service.LoginAsync(
            It.Is<UserLoginRequestDTO>(request =>
                request.Email == MedicoEmail && request.Password == MedicoPassword)), Times.Once);
    }

    [Fact]
    public async Task AccessWithoutFirebaseRoleClaimIsAllowedByLocalRole()
    {
        var harness = CreateHarness(EnabledOptions());
        SetupSession(harness, "uid-ingreso", includeRoleClaim: false);
        SetupUser(harness, "uid-ingreso", RolesConstants.Ingreso);

        var result = await harness.Controller.Access("Ingreso");

        Assert.IsType<LocalRedirectResult>(result);
        Assert.Single(harness.SignIns);
    }

    #endregion

    #region Acceso rechazado

    [Fact]
    public async Task MissingFirebaseTokenIsRejected()
    {
        var harness = CreateHarness(EnabledOptions());
        SetupSession(harness, "uid-ingreso", RolesConstants.Ingreso);
        harness.Firebase
            .Setup(service => service.LoginAsync(It.IsAny<UserLoginRequestDTO>()))
            .ReturnsAsync(new FirebaseSessionDto { LocalId = "uid-ingreso", IdToken = null });

        var result = await harness.Controller.Access("Ingreso");

        var statusCode = Assert.IsType<StatusCodeResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, statusCode.StatusCode);
        Assert.Empty(harness.SignIns);
    }

    [Fact]
    public async Task MissingIdentityUserIsRejectedAndNotCreated()
    {
        var harness = CreateHarness(EnabledOptions());
        SetupSession(harness, "uid-desconocido", RolesConstants.Ingreso);
        harness.Users.Setup(manager => manager.FindByIdAsync("uid-desconocido"))
            .ReturnsAsync((IdentityUser?)null);

        var result = await harness.Controller.Access("Ingreso");

        var statusCode = Assert.IsType<StatusCodeResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, statusCode.StatusCode);
        harness.Users.Verify(manager => manager.CreateAsync(It.IsAny<IdentityUser>()), Times.Never);
        harness.Users.Verify(manager => manager.AddToRoleAsync(It.IsAny<IdentityUser>(), It.IsAny<string>()), Times.Never);
        Assert.Empty(harness.SignIns);
    }

    [Theory]
    [InlineData(RolesConstants.Admin)]
    [InlineData(RolesConstants.Medico)]
    public async Task WrongIdentityRoleIsRejected(string role)
    {
        var harness = CreateHarness(EnabledOptions());
        SetupSession(harness, "uid-ingreso", RolesConstants.Ingreso);
        SetupUser(harness, "uid-ingreso", role);

        var result = await harness.Controller.Access("Ingreso");

        var statusCode = Assert.IsType<StatusCodeResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, statusCode.StatusCode);
        Assert.Empty(harness.SignIns);
    }

    [Fact]
    public async Task MultipleIdentityRolesAreRejected()
    {
        var harness = CreateHarness(EnabledOptions());
        SetupSession(harness, "uid-medico", RolesConstants.Medico);
        SetupUser(harness, "uid-medico", RolesConstants.Medico, RolesConstants.Admin);

        var result = await harness.Controller.Access("Medico");

        var statusCode = Assert.IsType<StatusCodeResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, statusCode.StatusCode);
        Assert.Empty(harness.SignIns);
    }

    [Fact]
    public async Task ContradictoryFirebaseRoleClaimIsRejected()
    {
        var harness = CreateHarness(EnabledOptions());
        SetupSession(harness, "uid-ingreso", RolesConstants.Admin);
        SetupUser(harness, "uid-ingreso", RolesConstants.Ingreso);

        var result = await harness.Controller.Access("Ingreso");

        var statusCode = Assert.IsType<StatusCodeResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, statusCode.StatusCode);
        Assert.Empty(harness.SignIns);
    }

    [Fact]
    public async Task FirebaseLoginFailureIsRejectedWithoutDetails()
    {
        var harness = CreateHarness(EnabledOptions());
        harness.Firebase
            .Setup(service => service.LoginAsync(It.IsAny<UserLoginRequestDTO>()))
            .ThrowsAsync(new InvalidOperationException("INVALID_PASSWORD"));

        var result = await harness.Controller.Access("Ingreso");

        var statusCode = Assert.IsType<StatusCodeResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, statusCode.StatusCode);
        Assert.Empty(harness.SignIns);
    }

    #endregion

    #region Protecciones del endpoint

    [Fact]
    public void AccessEndpointRequiresAntiforgeryAndRateLimiting()
    {
        var method = typeof(DemoController).GetMethod(nameof(DemoController.Access))!;

        Assert.NotEmpty(method.GetCustomAttributes(typeof(ValidateAntiForgeryTokenAttribute), true));

        var rateLimiting = method
            .GetCustomAttributes(typeof(EnableRateLimitingAttribute), true)
            .Cast<EnableRateLimitingAttribute>();
        Assert.Contains(rateLimiting, attribute => attribute.PolicyName == "DemoAccess");

        Assert.NotEmpty(typeof(DemoController).GetCustomAttributes(typeof(AllowAnonymousAttribute), true));
    }

    [Fact]
    public void ConfiguredCredentialsAreNotExposedByTheViewModel()
    {
        var harness = CreateHarness(EnabledOptions());

        var view = Assert.IsType<ViewResult>(harness.Controller.Index());
        var model = Assert.IsType<Turnero.Web.Models.DemoIndexViewModel>(view.Model);
        var serialized = System.Text.Json.JsonSerializer.Serialize(model);

        Assert.True(model.IsAvailable);
        Assert.DoesNotContain(IngresoEmail, serialized);
        Assert.DoesNotContain(IngresoPassword, serialized);
        Assert.DoesNotContain(MedicoPassword, serialized);
    }

    #endregion
}
