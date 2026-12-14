using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace Turnero.Web.Demo;

/// <summary>
/// Aplica <see cref="DemoModePageFilter"/> a todas las Razor Pages
/// (incluidas las del área Identity).
/// </summary>
public sealed class DemoModePageConvention : IPageApplicationModelConvention
{
    public void Apply(PageApplicationModel model)
    {
        model.Filters.Add(new TypeFilterAttribute(typeof(DemoModePageFilter)));
    }
}
