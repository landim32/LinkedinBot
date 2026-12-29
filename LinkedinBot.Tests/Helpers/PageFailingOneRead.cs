using System.Reflection;
using System.Runtime.ExceptionServices;
using Microsoft.Playwright;

namespace LinkedinBot.Tests.Helpers;

/// <summary>
/// A real page whose first cookie read after the login page was opened fails like a read interrupted by a navigation.
/// Everything else goes to the real page.
/// </summary>
public class PageFailingOneRead : DispatchProxy
{
    private IPage _page = null!;
    private bool _loginOpened;

    /// <summary>Whether the failure happened.</summary>
    public bool Failed { get; private set; }

    public static IPage Over(IPage page, out PageFailingOneRead failing)
    {
        var proxy = Create<IPage, PageFailingOneRead>();
        failing = (PageFailingOneRead)(object)proxy;
        failing._page = page;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        if (method!.Name == nameof(IPage.GotoAsync) && ((string)args![0]!).EndsWith("/login"))
            _loginOpened = true;
        // The cookies are read through the context.
        if (method.Name == "get_" + nameof(IPage.Context) && _loginOpened && !Failed)
        {
            Failed = true;
            throw new PlaywrightException("Execution context was destroyed, most likely because of a navigation");
        }

        try
        {
            return method.Invoke(_page, args);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            ExceptionDispatchInfo.Throw(ex.InnerException);
            throw;
        }
    }
}
